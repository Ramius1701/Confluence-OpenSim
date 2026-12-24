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
using OpenMetaverse;
using log4net;
using Nini.Config;
using System.Reflection;
using OpenSim.Services.Base;
using OpenSim.Services.Interfaces;
using OpenSim.Data;
using OpenSim.Framework;

namespace OpenSim.Services.InventoryService
{
    public class XInventoryService : ServiceBase, IInventoryService
    {
        private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        protected IXInventoryData m_Database;
        protected bool m_AllowDelete = true;

        /// <summary>
        /// False for a service that regions of other grids write to (the Hypergrid inventory services). Such a
        /// caller cannot vouch for a script's Experience link, so an item it adds has none and an item it
        /// updates keeps the link this grid stored.
        /// </summary>
        protected bool m_AcceptsExperienceLinks = true;
        protected string m_ConfigName = "InventoryService";

        public XInventoryService(IConfigSource config)
            : this(config, "InventoryService")
        {
        }

        public XInventoryService(IConfigSource config, string configName) : base(config)
        {
            if (configName != string.Empty)
                m_ConfigName = configName;

            string dllName = string.Empty;
            string connString = string.Empty;
            //string realm = "Inventory"; // OSG version doesn't use this

            //
            // Try reading the [InventoryService] section first, if it exists
            //
            IConfig authConfig = config.Configs[m_ConfigName];
            if (authConfig != null)
            {
                dllName = authConfig.GetString("StorageProvider", dllName);
                connString = authConfig.GetString("ConnectionString", connString);
                m_AllowDelete = authConfig.GetBoolean("AllowDelete", true);
                // realm = authConfig.GetString("Realm", realm);
            }

            //
            // Try reading the [DatabaseService] section, if it exists
            //
            IConfig dbConfig = config.Configs["DatabaseService"];
            if (dbConfig != null)
            {
                if (dllName.Length == 0)
                    dllName = dbConfig.GetString("StorageProvider", string.Empty);
                if (connString.Length == 0)
                    connString = dbConfig.GetString("ConnectionString", string.Empty);
            }

            //
            // We tried, but this doesn't exist. We can't proceed.
            //
            if (dllName.Length == 0)
                throw new Exception("No StorageProvider configured");

            m_Database = LoadPlugin<IXInventoryData>(dllName, [connString, string.Empty]);

            if (m_Database == null)
                throw new Exception("Could not find a storage interface in the given module");
        }

        public virtual bool CreateUserInventory(UUID principalID)
        {
            // This is braindeaad. We can't ever communicate that we fixed
            // an existing inventory. Well, just return root folder status,
            // but check sanity anyway.
            //
            bool result = false;

            InventoryFolderBase rootFolder = GetRootFolder(principalID);

            if (rootFolder == null)
            {
                rootFolder = ConvertToOpenSim(CreateFolder(principalID, UUID.Zero, (int)FolderType.Root, InventoryFolderBase.ROOT_FOLDER_NAME));
                result = true;
            }

            XInventoryFolder[] sysFolders = GetSystemFolders(principalID, rootFolder.ID);

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Animation))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Animation, "Animations");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.BodyPart))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.BodyPart, "Body Parts");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.CallingCard))
            {
                XInventoryFolder folder = CreateFolder(principalID, rootFolder.ID, (int)FolderType.CallingCard, "Calling Cards");
                folder = CreateFolder(principalID, folder.folderID, (int)FolderType.CallingCard, "Friends");
                CreateFolder(principalID, folder.folderID, (int)FolderType.CallingCard, "All");
            }

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Clothing))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Clothing, "Clothing");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.CurrentOutfit))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.CurrentOutfit, "Current Outfit");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Favorites))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Favorites, "Favorites");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Gesture))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Gesture, "Gestures");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Landmark))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Landmark, "Landmarks");

            // [Tranquillity #537] The Linden viewer and Firestorm make My Outfits at login when the root has none
            // (LLInventoryModel::createCommonSystemCategories). Made here, it is also there for clients that do not make it.
            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.MyOutfits))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.MyOutfits, "My Outfits");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.LostAndFound))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.LostAndFound, "Lost And Found");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.MarketplaceListings))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.MarketplaceListings, "Marketplace Listings");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Notecard))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Notecard, "Notecards");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Object))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Object, "Objects");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Snapshot))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Snapshot, "Photo Album");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.LSLText))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.LSLText, "Scripts");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Sound))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Sound, "Sounds");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Texture))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Texture, "Textures");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Trash))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Trash, "Trash");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Settings))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Settings, "Settings");

            if (!Array.Exists(sysFolders, f => f.type == (int)FolderType.Material))
                CreateFolder(principalID, rootFolder.ID, (int)FolderType.Material, "Materials");

            return result;
        }

        protected XInventoryFolder CreateFolder(UUID principalID, UUID parentID, int type, string name)
        {
            var newFolder = new XInventoryFolder
            {
                folderName = name,
                type = type,
                version = 1,
                folderID = UUID.Random(),
                agentID = principalID,
                parentFolderID = parentID
            };

            m_Database.StoreFolder(newFolder);

            return newFolder;
        }

        protected virtual XInventoryFolder[] GetSystemFolders(UUID principalID, UUID rootID)
        {
            //m_log.DebugFormat("[XINVENTORY SERVICE]: Getting system folders for {0}", principalID);

            XInventoryFolder[] allFolders = m_Database.GetFolders(
                    [ "agentID", "parentFolderID" ],
                    [ principalID.ToString(), rootID.ToString() ]);

            XInventoryFolder[] sysFolders = Array.FindAll(allFolders, f => f.type > 0);

            //m_log.DebugFormat(
            //    "[XINVENTORY SERVICE]: Found {0} system folders for {1}", sysFolders.Length, principalID);

            return sysFolders;
        }

        public virtual List<InventoryFolderBase> GetInventorySkeleton(UUID principalID)
        {
            XInventoryFolder[] allFolders = m_Database.GetFolders(
                    [ "agentID" ],
                    [ principalID.ToString() ]);

            if (allFolders.Length == 0)
                return null;

            List<InventoryFolderBase> folders = [];

            foreach (XInventoryFolder x in allFolders)
            {
                //m_log.DebugFormat("[XINVENTORY SERVICE]: Adding folder {0} to skeleton", x.folderName);
                folders.Add(ConvertToOpenSim(x));
            }

            return folders;
        }

        public virtual InventoryFolderBase GetRootFolder(UUID principalID)
        {
            XInventoryFolder[] folders = m_Database.GetFolders(
                    [ "agentID", "parentFolderID" ],
                    [ principalID.ToString(), UUID.Zero.ToString() ]);

            if (folders.Length == 0)
                return null;

            XInventoryFolder root = null;
            foreach (XInventoryFolder folder in folders)
            {
                if (folder.folderName == InventoryFolderBase.ROOT_FOLDER_NAME)
                {
                    root = folder;
                    break;
                }
            }

            root ??= folders[0]; //oops

            return ConvertToOpenSim(root);
        }

        public virtual InventoryFolderBase GetFolderForType(UUID principalID, FolderType type)
        {
//            m_log.DebugFormat("[XINVENTORY SERVICE]: Getting folder type {0} for user {1}", type, principalID);

            InventoryFolderBase rootFolder = GetRootFolder(principalID);

            if (rootFolder == null)
            {
                m_log.WarnFormat(
                    "[XINVENTORY]: Found no root folder for {0} in GetFolderForType() when looking for {1}",
                    principalID, type);

                return null;
            }

            return GetSystemFolderForType(rootFolder, type);
        }

        private InventoryFolderBase GetSystemFolderForType(InventoryFolderBase rootFolder, FolderType type)
        {
            //m_log.DebugFormat("[XINVENTORY SERVICE]: Getting folder type {0}", type);

            if (type == FolderType.Root)
                return rootFolder;

            XInventoryFolder[] folders = m_Database.GetFolders(
                    ["agentID", "parentFolderID", "type"],
                    [rootFolder.Owner.ToString(), rootFolder.ID.ToString(), ((int)type).ToString()]);

            if (folders.Length == 0)
            {
                //m_log.WarnFormat("[XINVENTORY SERVICE]: Found no folder for type {0} ", type);
                return null;
            }

            //m_log.DebugFormat(
            //    "[XINVENTORY SERVICE]: Found folder {0} {1} for type {2}",
            //    folders[0].folderName, folders[0].folderID, type);

            return ConvertToOpenSim(folders[0]);
        }

        public virtual InventoryCollection GetFolderContent(UUID principalID, UUID folderID)
        {
            //m_log.DebugFormat("[XINVENTORY SERVICE]: Fetch contents for folder {0}", folderID.ToString());
            InventoryCollection inventory = new()
            {
                OwnerID = principalID,
                FolderID = folderID,
                Folders = [],
                Items = []
            };

            // A folder that is not there, or is not this principal's, comes back empty with version zero.
            InventoryFolderBase folder = GetFolder(principalID, folderID);
            if (folder is null)
                return inventory;

            inventory.Version = folder.Version;
            inventory.OwnerID = folder.Owner;

            XInventoryFolder[] folders = m_Database.GetFolders(
                    OwnedFields("parentFolderID", "agentID", principalID),
                    OwnedValues(folderID, principalID));

            foreach (XInventoryFolder x in folders)
            {
                //m_log.DebugFormat("[XINVENTORY]: Adding folder {0} to response", x.folderName);
                inventory.Folders.Add(ConvertToOpenSim(x));
            }

            XInventoryItem[] items = m_Database.GetItems(
                    OwnedFields("parentFolderID", "avatarID", principalID),
                    OwnedValues(folderID, principalID));

            foreach (XInventoryItem i in items)
            {
                //m_log.DebugFormat("[XINVENTORY]: Adding item {0} to response", i.inventoryName);
                inventory.Items.Add(ConvertToOpenSim(i));
            }

            return inventory;
        }

        // [Confluence] Tranquillity 36addaea0a: what a caller may read, move and delete is held to the principal it names.
        // The queries used to go by ID alone, so anyone who had an ID reached another resident's inventory. A read that
        // names no principal (UUID.Zero, an old connector) still goes by ID; a move or delete that names none is refused.
        private static string[] OwnedFields(string idField, string ownerField, UUID principalID)
        {
            return principalID.IsZero() ? [idField] : [idField, ownerField];
        }

        private static string[] OwnedValues(UUID id, UUID principalID)
        {
            return principalID.IsZero() ? [id.ToString()] : [id.ToString(), principalID.ToString()];
        }

        public virtual InventoryCollection[] GetMultipleFoldersContent(UUID principalID, UUID[] folderIDs)
        {
            InventoryCollection[] multiple = new InventoryCollection[folderIDs.Length];
            int i = 0;
            foreach (UUID fid in folderIDs)
                multiple[i++] = GetFolderContent(principalID, fid);

            return multiple;
        }

        public virtual List<InventoryItemBase> GetFolderItems(UUID principalID, UUID folderID)
        {
//            m_log.DebugFormat("[XINVENTORY]: Fetch items for folder {0}", folderID);

            List<InventoryItemBase> invItems = new();

            XInventoryItem[] items = m_Database.GetItems(
                    OwnedFields("parentFolderID", "avatarID", principalID),
                    OwnedValues(folderID, principalID));

            foreach (XInventoryItem i in items)
                invItems.Add(ConvertToOpenSim(i));

            return invItems;
        }

        public virtual bool AddFolder(InventoryFolderBase folder)
        {
//            m_log.DebugFormat("[XINVENTORY]: Add folder {0} type {1} in parent {2}", folder.Name, folder.Type, folder.ParentID);

            // By ID alone: the viewer picks a new folder's ID, and storing one that another resident already has would
            // replace their folder.
            InventoryFolderBase check = GetFolder(UUID.Zero, folder.ID);
            if (check != null)
                return false;

            if (folder.Type != (short)FolderType.None)
            {
                InventoryFolderBase rootFolder = GetRootFolder(folder.Owner);

                if (rootFolder == null)
                {
                    m_log.WarnFormat(
                        "[XINVENTORY]: Found no root folder for {0} in AddFolder() when looking for {1}",
                        folder.Owner, folder.Type);

                    return false;
                }

                // Check we're not trying to add this as a system folder.
                if (folder.ParentID == rootFolder.ID)
                {
                    InventoryFolderBase existingSystemFolder = GetSystemFolderForType(rootFolder, (FolderType)folder.Type);

                    if (existingSystemFolder != null)
                    {
                        m_log.WarnFormat(
                            "[XINVENTORY]: System folder of type {0} already exists when tried to add {1} to {2} for {3}",
                            folder.Type, folder.Name, folder.ParentID, folder.Owner);

                        return false;
                    }
                }
            }

            XInventoryFolder xFolder = ConvertFromOpenSim(folder);
            return m_Database.StoreFolder(xFolder);
        }

        public virtual bool UpdateFolder(InventoryFolderBase folder)
        {
//            m_log.DebugFormat("[XINVENTORY]: Update folder {0} {1} ({2})", folder.Name, folder.Type, folder.ID);

            XInventoryFolder xFolder = ConvertFromOpenSim(folder);
            InventoryFolderBase check = GetFolder(folder.Owner, folder.ID);

            if (check == null)
                return AddFolder(folder);

            if ((check.Type != (short)FolderType.None || xFolder.type != (short)FolderType.None)
                && (check.Type != (short)FolderType.Outfit || xFolder.type != (short)FolderType.Outfit))
            {
                if (xFolder.version < check.Version)
                {
//                    m_log.DebugFormat("[XINVENTORY]: {0} < {1} can't do", xFolder.version, check.Version);
                    return false;
                }

                check.Version = (ushort)xFolder.version;
                xFolder = ConvertFromOpenSim(check);

//                m_log.DebugFormat(
//                    "[XINVENTORY]: Storing version only update to system folder {0} {1} {2}",
//                    xFolder.folderName, xFolder.version, xFolder.type);

                return m_Database.StoreFolder(xFolder);
            }

            if (xFolder.version < check.Version)
                xFolder.version = check.Version;

            xFolder.folderID = check.ID;

            return m_Database.StoreFolder(xFolder);
        }

        public virtual bool MoveFolder(InventoryFolderBase folder)
        {
            // [Confluence] both the folder and where it goes must be the owner's
            if (folder.Owner.IsZero()
                || GetFolder(folder.Owner, folder.ID) is null
                || GetFolder(folder.Owner, folder.ParentID) is null)
                return false;

            return m_Database.MoveFolder(folder.ID.ToString(), folder.ParentID.ToString());
        }

        public virtual bool DeleteFolders(UUID principalID, List<UUID> folderIDs)
        {
            return DeleteFolders(principalID, folderIDs, true);
        }

        // Not part of IInventoryService - only makes sense as an admin
        // account-decommission action from Robust's own WebUI, never
        // something a region should be able to trigger remotely. Goes
        // straight to the data layer rather than DeleteFolders(principalID,
        // folderIDs) above, which refuses anything outside Trash/Lost by
        // design (onlyIfTrash) - the wrong rule for a full account wipe.
        // Deletes the inventory structure (folders/items) only - the
        // underlying assets those items point to are never touched here.
        public virtual bool DeleteAllUserInventory(UUID principalID)
        {
            if (!m_AllowDelete)
                return false;

            m_Database.DeleteItems("avatarID", principalID.ToString());
            m_Database.DeleteFolders("agentID", principalID.ToString());
            return true;
        }

        public virtual bool DeleteFolders(UUID principalID, List<UUID> folderIDs, bool onlyIfTrash)
        {
            if (!m_AllowDelete)
                return false;

            if (principalID.IsZero())
                return false;

            foreach (UUID id in folderIDs)
            {
                // [Confluence] only the principal's own folders
                if (GetFolder(principalID, id) is null)
                    continue;
                //if (onlyIfTrash && !ParentIsTrash(id))
                if (onlyIfTrash && !ParentIsTrashOrLost(id))
                    continue;
                //m_log.InfoFormat("[XINVENTORY SERVICE]: Delete folder {0}", id);
                InventoryFolderBase f = new() { ID = id };
                PurgeFolder(f, onlyIfTrash);
                m_Database.DeleteFolders("folderID", id.ToString());
            }

            return true;
        }

        public virtual bool PurgeFolder(InventoryFolderBase folder)
        {
            return PurgeFolder(folder, true);
        }

        public virtual bool PurgeFolder(InventoryFolderBase folder, bool onlyIfTrash)
        {
            if (!m_AllowDelete)
                return false;

            // [Confluence] A region that has not been updated names no owner; it goes by ID, as before.
            if (folder.Owner.IsNotZero() && GetFolder(folder.Owner, folder.ID) is null)
                return false;

            //if (onlyIfTrash && !ParentIsTrash(folder.ID))
            if (onlyIfTrash && !ParentIsTrashOrLost(folder.ID))
                return false;

            XInventoryFolder[] subFolders = m_Database.GetFolders(["parentFolderID"], [folder.ID.ToString()]);

            foreach (XInventoryFolder x in subFolders)
            {
                PurgeFolder(ConvertToOpenSim(x), onlyIfTrash);
                m_Database.DeleteFolders("folderID", x.folderID.ToString());
            }

            m_Database.DeleteItems("parentFolderID", folder.ID.ToString());

            return true;
        }

        public virtual bool AddItem(InventoryItemBase item)
        {
//            m_log.DebugFormat(
//                "[XINVENTORY SERVICE]: Adding item {0} {1} to folder {2} for {3}", item.Name, item.ID, item.Folder, item.Owner);

            // [Confluence] Tranquillity 36addaea0a: an item goes only into a folder of its own owner. One stored in a folder
            // that is missing or is somebody else's was never seen again.
            if (item.Folder.IsZero())
                return false;
            InventoryFolderBase folder = GetFolder(item.Owner, item.Folder);
            if (folder is null)
                return false;
            if (item.Owner.IsZero())
                item.Owner = folder.Owner;

            if (!m_AcceptsExperienceLinks)
                item.ExperienceID = UUID.Zero;

            return m_Database.StoreItem(ConvertFromOpenSim(item));
        }

        public virtual bool UpdateItem(InventoryItemBase item)
        {
            if (!m_AllowDelete)
                if (item.AssetType == (sbyte)AssetType.Link || item.AssetType == (sbyte)AssetType.LinkFolder)
                    return false;

//            m_log.InfoFormat(
//                "[XINVENTORY SERVICE]: Updating item {0} {1} in folder {2}", item.Name, item.ID, item.Folder);

            InventoryItemBase retrievedItem = GetItem(item.Owner, item.ID);

            if (retrievedItem == null)
            {
                m_log.WarnFormat(
                    "[XINVENTORY SERVICE]: Tried to update item {0} {1}, owner {2} but no existing item found.",
                    item.Name, item.ID, item.Owner);

                return false;
            }

            // Do not allow invariants to change.  Changes to folder ID occur in MoveItems()
            if (retrievedItem.InvType != item.InvType
                || retrievedItem.AssetType != item.AssetType
                || retrievedItem.Folder != item.Folder
                || retrievedItem.CreatorIdentification != item.CreatorIdentification
                || retrievedItem.Owner != item.Owner)
            {
                m_log.WarnFormat(
                    "[XINVENTORY SERVICE]: Caller to UpdateItem() for {0} {1} tried to alter property(s) that should be invariant, (InvType, AssetType, Folder, CreatorIdentification, Owner), existing ({2}, {3}, {4}, {5}, {6}), update ({7}, {8}, {9}, {10}, {11})",
                    retrievedItem.Name,
                    retrievedItem.ID,
                    retrievedItem.InvType,
                    retrievedItem.AssetType,
                    retrievedItem.Folder,
                    retrievedItem.CreatorIdentification,
                    retrievedItem.Owner,
                    item.InvType,
                    item.AssetType,
                    item.Folder,
                    item.CreatorIdentification,
                    item.Owner);

                item.InvType = retrievedItem.InvType;
                item.AssetType = retrievedItem.AssetType;
                item.Folder = retrievedItem.Folder;
                item.CreatorIdentification = retrievedItem.CreatorIdentification;
                item.Owner = retrievedItem.Owner;
            }

            if (!m_AcceptsExperienceLinks)
                item.ExperienceID = retrievedItem.ExperienceID;

            return m_Database.StoreItem(ConvertFromOpenSim(item));
        }

        public virtual bool MoveItems(UUID principalID, List<InventoryItemBase> items)
        {
            if (principalID.IsZero() || items is null)
                return false;

            // [Confluence] One refused or missing item does not hold back the rest of the viewer's batch, but the
            // caller is told that not all of it was done. (Tranquillity refuses the whole batch.)
            bool all = true;
            foreach (InventoryItemBase i in items)
            {
                all &= GetItem(principalID, i.ID) is not null
                    && GetFolder(principalID, i.Folder) is not null
                    && m_Database.MoveItem(i.ID.ToString(), i.Folder.ToString());
            }

            return all;
        }

        public virtual bool DeleteItems(UUID principalID, List<UUID> itemIDs)
        {
            if (principalID.IsZero() || itemIDs is null)
                return false;

            bool all = true;
            if (!m_AllowDelete)
            {
                // We must still allow links and links to folders to be deleted, otherwise they will build up
                // in the player's inventory until they can no longer log in.  Deletions of links due to code bugs or
                // similar is inconvenient but on a par with accidental movement of items.  The original item is never
                // touched.
                foreach (UUID id in itemIDs)
                {
                    if (!m_Database.DeleteItems(
                        ["inventoryID", "avatarID", "assetType"],
                        [id.ToString(), principalID.ToString(), ((sbyte)AssetType.Link).ToString()]))
                    {
                        m_Database.DeleteItems(
                            ["inventoryID", "avatarID", "assetType"],
                            [id.ToString(), principalID.ToString(), ((sbyte)AssetType.LinkFolder).ToString()]);
                    }
                }
            }
            else
            {
                // False when an item was not there to delete, which is how a caller that must consume a no-copy item
                // learns that it did not.
                foreach (UUID id in itemIDs)
                    all &= m_Database.DeleteItems(["inventoryID", "avatarID"], [id.ToString(), principalID.ToString()]);
            }

            return all;
        }

        public virtual InventoryItemBase GetItem(UUID principalID, UUID itemID)
        {
            XInventoryItem[] items = m_Database.GetItems(
                    OwnedFields("inventoryID", "avatarID", principalID),
                    OwnedValues(itemID, principalID));

            if (items.Length == 0)
                return null;

            return ConvertToOpenSim(items[0]);
        }

        public virtual InventoryItemBase[] GetMultipleItems(UUID userID, UUID[] ids)
        {
            InventoryItemBase[] items = new InventoryItemBase[ids.Length];
            int i = 0;
            foreach (UUID id in ids)
                items[i++] = GetItem(userID, id);

            return items;
        }

        public virtual InventoryFolderBase GetFolder(UUID principalID, UUID folderID)
        {
            XInventoryFolder[] folders = m_Database.GetFolders(
                    OwnedFields("folderID", "agentID", principalID),
                    OwnedValues(folderID, principalID));

            if (folders.Length == 0)
                return null;

            return ConvertToOpenSim(folders[0]);
        }

        public virtual List<InventoryItemBase> GetActiveGestures(UUID principalID)
        {
            XInventoryItem[] items = m_Database.GetActiveGestures(principalID);

            if (items.Length == 0)
                return new List<InventoryItemBase>();

            List<InventoryItemBase> ret = new();

            foreach (XInventoryItem x in items)
                ret.Add(ConvertToOpenSim(x));

            return ret;
        }

        public virtual int GetAssetPermissions(UUID principalID, UUID assetID)
        {
            return m_Database.GetAssetPermissions(principalID, assetID);
        }

        // Unused.
        //
        public bool HasInventoryForUser(UUID userID)
        {
            return false;
        }

        // CM Helpers
        //
        protected static InventoryFolderBase ConvertToOpenSim(XInventoryFolder folder)
        {
            return new InventoryFolderBase
            {
                ParentID = folder.parentFolderID,
                Type = (short)folder.type,
                Version = (ushort)folder.version,
                Name = folder.folderName,
                Owner = folder.agentID,
                ID = folder.folderID,
                Thumbnail = folder.thumbnail
            };
        }

        protected static XInventoryFolder ConvertFromOpenSim(InventoryFolderBase folder)
        {
            return new XInventoryFolder
            {
                parentFolderID = folder.ParentID,
                type = (int)folder.Type,
                version = (int)folder.Version,
                folderName = folder.Name,
                agentID = folder.Owner,
                folderID = folder.ID,
                thumbnail = folder.Thumbnail
            };
        }

        protected static InventoryItemBase ConvertToOpenSim(XInventoryItem item)
        {
            return new InventoryItemBase
            {
                AssetID = item.assetID,
                AssetType = item.assetType,
                Name = item.inventoryName,
                Owner = item.avatarID,
                ID = item.inventoryID,
                InvType = item.invType,
                Folder = item.parentFolderID,
                CreatorIdentification = item.creatorID,
                Description = item.inventoryDescription,
                NextPermissions = (uint)item.inventoryNextPermissions,
                CurrentPermissions = (uint)item.inventoryCurrentPermissions,
                BasePermissions = (uint)item.inventoryBasePermissions,
                EveryOnePermissions = (uint)item.inventoryEveryOnePermissions,
                GroupPermissions = (uint)item.inventoryGroupPermissions,
                GroupID = item.groupID,
                GroupOwned = item.groupOwned != 0,
                SalePrice = item.salePrice,
                SaleType = (byte)item.saleType,
                Flags = (uint)item.flags,
                CreationDate = item.creationDate,
                Thumbnail = item.thumbnail,
                ExperienceID = item.experienceID
            };
        }

        protected static XInventoryItem ConvertFromOpenSim(InventoryItemBase item)
        {
            return new XInventoryItem
            {
                assetID = item.AssetID,
                assetType = item.AssetType,
                inventoryName = item.Name,
                avatarID = item.Owner,
                inventoryID = item.ID,
                invType = item.InvType,
                parentFolderID = item.Folder,
                creatorID = item.CreatorIdentification,
                inventoryDescription = item.Description,
                inventoryNextPermissions = (int)item.NextPermissions,
                inventoryCurrentPermissions = (int)item.CurrentPermissions,
                inventoryBasePermissions = (int)item.BasePermissions,
                inventoryEveryOnePermissions = (int)item.EveryOnePermissions,
                inventoryGroupPermissions = (int)item.GroupPermissions,
                groupID = item.GroupID,
                groupOwned = item.GroupOwned ? 1 : 0,
                salePrice = item.SalePrice,
                saleType = (int)item.SaleType,
                flags = (int)item.Flags,
                creationDate = item.CreationDate,
                thumbnail = item.Thumbnail,
                experienceID = item.ExperienceID
            };
        }

        private bool ParentIsTrash(UUID folderID)
        {
            XInventoryFolder[] folder = m_Database.GetFolders(["folderID"], [folderID.ToString()]);
            if (folder.Length < 1)
                return false;

            if (folder[0].type == (int)FolderType.Trash)
                return true;

            UUID parentFolder = folder[0].parentFolderID;

            while (!parentFolder.IsZero())
            {
                XInventoryFolder[] parent = m_Database.GetFolders(["folderID"], [parentFolder.ToString()]);
                if (parent.Length < 1)
                    return false;

                if (parent[0].type == (int)FolderType.Trash)
                    return true;
                if (parent[0].type == (int)FolderType.Root)
                    return false;

                parentFolder = parent[0].parentFolderID;
            }
            return false;
        }

        private bool ParentIsTrashOrLost(UUID folderID)
        {
            XInventoryFolder[] folder = m_Database.GetFolders(["folderID"], [folderID.ToString()]);
            if (folder.Length < 1)
                return false;

            if (folder[0].type == (int)FolderType.Trash || folder[0].type == (int)FolderType.LostAndFound)
                return true;

            UUID parentFolder = folder[0].parentFolderID;

            while (parentFolder.IsNotZero())
            {
                XInventoryFolder[] parent = m_Database.GetFolders(["folderID"], [parentFolder.ToString()]);
                if (parent.Length < 1)
                    return false;

                if (parent[0].type == (int)FolderType.Trash || folder[0].type == (int)FolderType.LostAndFound)
                    return true;
                if (parent[0].type == (int)FolderType.Root)
                    return false;

                parentFolder = parent[0].parentFolderID;
            }
            return false;
        }

    }
}
