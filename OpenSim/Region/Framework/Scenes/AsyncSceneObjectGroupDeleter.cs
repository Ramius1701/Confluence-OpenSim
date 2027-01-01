/*
 * Copyright (c) Contributors, http://opensimulator.org/
 * See CONTRIBUTORS.TXT for a full list of copyright holders.
 *
 * Redistribution and use in source and binary forms, with or without
 * modification, are permitted provided that the following conditions are met:
 *     * Redistributions of source code must retain the above copyright
 *       notice, this list of conditions and the following disclaimer.
 *     * Redistributions in binary form must reproduce the above copyright
 *       notice, this list of conditions and the following disclaimer in the
 *       documentation and/or other materials provided with the distribution.
 *     * Neither the name of the OpenSimulator Project nor the
 *       names of its contributors may be used to endorse or promote products
 *       derived from this software without specific prior written permission.
 *
 * THIS SOFTWARE IS PROVIDED BY THE DEVELOPERS ``AS IS'' AND ANY
 * EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
 * WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
 * DISCLAIMED. IN NO EVENT SHALL THE CONTRIBUTORS BE LIABLE FOR ANY
 * DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
 * (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
 * LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
 * ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
 * (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
 * SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
 */

using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using log4net;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Region.Framework.Interfaces;

namespace OpenSim.Region.Framework.Scenes
{
    class DeleteToInventoryHolder
    {
        public DeRezAction action;
        public IClientAPI remoteClient;
        public List<SceneObjectGroup> objectGroups;
        public UUID folderID;
        public bool permissionToDelete;
    }

    /// <summary>
    /// Asynchronously derez objects.  This is used to derez large number of objects to inventory without holding
    /// up the main client thread.
    /// </summary>
    public class AsyncSceneObjectGroupDeleter
    {
        private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);
        /// <value>
        /// Is the deleter currently enabled?
        /// </value>
        public bool Enabled;
        private Scene m_scene;

        // [Confluence] One queue for each region. They were static, so with several regions in one simulator an object could
        // be handled by the deleter of another region than its own.
        private readonly ConcurrentQueue<DeleteToInventoryHolder> m_inventoryDeletes = new();
        private readonly object m_threadLock = new();
        private readonly object m_drainLock = new();
        private bool m_running;

        public AsyncSceneObjectGroupDeleter(Scene scene)
        {
            m_scene = scene;
        }

        /// <summary>
        /// Delete the given object from the scene
        /// </summary>
        public void DeleteToInventory(DeRezAction action, UUID folderID,
                List<SceneObjectGroup> objectGroups, IClientAPI remoteClient,
                bool permissionToDelete)
        {
            // [Confluence] After OpenSim-Tranquillity #832. The object leaves the region only when it is safely in the
            // inventory: until then it is marked, not removed. An object another request is taking is left to that one.
            if (permissionToDelete)
            {
                objectGroups = objectGroups.FindAll(g => g.BeginDelivery());
                if (objectGroups.Count == 0)
                    return;
            }

            m_inventoryDeletes.Enqueue(new DeleteToInventoryHolder
            {
                action = action,
                folderID = folderID,
                objectGroups = objectGroups,
                remoteClient = remoteClient,
                permissionToDelete = permissionToDelete
            });

            lock (m_threadLock)
            {
                if (m_running)
                    return;
                m_running = true;
            }

            if (Enabled)
                Util.FireAndForget(x => InventoryDeQueueAndDelete());
            else
                InventoryDeQueueAndDelete();
        }

        /// <summary>
        /// Move the objects in the queue to inventory.  Then delete them properly from the scene.
        /// </summary>
        public void InventoryDeQueueAndDelete()
        {
            lock (m_drainLock)
            {
                int count = 0;
                while (true)
                {
                    while (m_inventoryDeletes.TryDequeue(out DeleteToInventoryHolder x))
                    {
                        // One owner at a time, as the inventory module bundles them: what fails for one owner's objects
                        // says nothing about another's.
                        foreach (IGrouping<UUID, SceneObjectGroup> owned in x.objectGroups.GroupBy(g => g.OwnerID).ToList())
                            Deliver(x, owned.ToList());

                        count += x.objectGroups.Count;
                        if (count > 256)
                        {
                            Thread.Sleep(50); // throttle
                            count = 0;
                        }
                    }

                    // Under the lock, so that a request that comes now either is seen here or starts a new run
                    lock (m_threadLock)
                    {
                        if (m_inventoryDeletes.IsEmpty)
                        {
                            m_running = false;
                            return;
                        }
                    }
                }
            }
        }

        private void Deliver(DeleteToInventoryHolder x, List<SceneObjectGroup> groups)
        {
            List<InventoryItemBase> items = null;
            try
            {
                items = m_scene.RequestModuleInterface<IInventoryAccessModule>()?.CopyToInventory(
                    x.action, x.folderID, groups, x.remoteClient, false);
            }
            catch (Exception e)
            {
                m_log.Error($"[ASYNC DELETER]: Could not copy {groups.Count} object(s) to inventory", e);
            }

            List<SceneObjectGroup> kept = new();
            for (int i = 0; i < groups.Count; i++)
            {
                // One item for each object, or a single one that holds them all; null when it could not be saved
                bool saved = items is not null && items.Count > 0 && (items.Count == groups.Count ? items[i] : items[0]) is not null;
                SceneObjectGroup g = groups[i];
                if (!saved && !(x.permissionToDelete && HasNoReceiver(x.action, g)))
                {
                    kept.Add(g);
                    if (x.permissionToDelete)
                    {
                        g.EndDelivery(true);
                        g.ScheduleGroupForUpdate(PrimUpdateFlags.FullUpdatewithAnimMatOvr); // what changed meanwhile was not sent
                    }
                    continue;
                }

                if (!x.permissionToDelete)
                    continue;

                try
                {
                    m_scene.DeleteSceneObject(g, false);
                }
                catch (Exception e)
                {
                    m_log.Error($"[ASYNC DELETER]: Could not remove {g.Name} {g.UUID} from the region after it was saved to inventory", e);
                }
                finally
                {
                    g.EndDelivery(false);
                }
            }

            if (kept.Count == 0)
                return;

            string what = kept.Count == 1 ? kept[0].Name : kept.Count + " objects";
            m_log.Warn($"[ASYNC DELETER]: {what} in {m_scene.Name} could not be saved to inventory ({x.action}); nothing was removed from the region");
            try
            {
                x.remoteClient?.SendAlertMessage($"Could not save {what} to inventory. Nothing was removed from the region. Please try again later.");
            }
            catch (Exception e)
            {
                m_log.Warn($"[ASYNC DELETER]: Could not tell {x.remoteClient.Name}: {e.Message}");
            }
        }

        /// <summary>An object of nobody has no inventory to go back to, and must still be removable.</summary>
        private static bool HasNoReceiver(DeRezAction action, SceneObjectGroup g)
        {
            SceneObjectPart root = g.RootPart;
            return action is DeRezAction.Return or DeRezAction.Delete
                && (root.OwnerID.Equals(root.GroupID) ? root.LastOwnerID : root.OwnerID).IsZero();
        }
    }
}
