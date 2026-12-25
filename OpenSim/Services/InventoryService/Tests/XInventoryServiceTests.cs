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
using Nini.Config;
using NUnit.Framework;
using OpenMetaverse;
using OpenSim.Framework;
using OpenSim.Server.Base;
using OpenSim.Services.Interfaces;
using OpenSim.Tests.Common;

namespace OpenSim.Services.InventoryService.Tests
{
    /// <summary>
    /// Tests for the XInventoryService
    /// </summary>
    /// <remarks>
    /// TODO: Fill out more tests.
    /// </remarks>
    [TestFixture]
    public class XInventoryServiceTests : OpenSimTestCase
    {
        private IInventoryService CreateXInventoryService()
        {
            IConfigSource config = new IniConfigSource();
            config.AddConfig("InventoryService");
            config.Configs["InventoryService"].Set("StorageProvider", "OpenSim.Tests.Common.dll");

            return ServerUtils.LoadPlugin<IInventoryService>(
                "OpenSim.Services.InventoryService.dll:XInventoryService", new Object[] { config });
        }

        /// <summary>
        /// Tests add item operation.
        /// </summary>
        /// <remarks>
        /// TODO: Test all operations.
        /// </remarks>
        [Test]
        public void TestAddItem()
        {
            TestHelpers.InMethod();

            string creatorId = TestHelpers.ParseTail(0x1).ToString();
            UUID ownerId = TestHelpers.ParseTail(0x2);
            UUID itemId = TestHelpers.ParseTail(0x10);
            UUID assetId = TestHelpers.ParseTail(0x20);
            int invType = (int)InventoryType.Animation;
            int assetType = (int)AssetType.Animation;
            string itemName = "item1";

            IInventoryService xis = CreateXInventoryService();
            Assert.That(xis.CreateUserInventory(ownerId), Is.True);
            UUID folderId = xis.GetRootFolder(ownerId).ID;

            InventoryItemBase itemToStore
                = new InventoryItemBase(itemId, ownerId)
                {
                    CreatorIdentification = creatorId.ToString(),
                    AssetID = assetId,
                    Name = itemName,
                    Folder = folderId,
                    InvType = invType,
                    AssetType = assetType
                };

            Assert.That(xis.AddItem(itemToStore), Is.True);

            InventoryItemBase itemRetrieved = xis.GetItem(UUID.Zero, itemId);

            Assert.That(itemRetrieved, Is.Not.Null);
            Assert.That(itemRetrieved.CreatorId, Is.EqualTo(creatorId));
            Assert.That(itemRetrieved.Owner, Is.EqualTo(ownerId));
            Assert.That(itemRetrieved.AssetID, Is.EqualTo(assetId));
            Assert.That(itemRetrieved.Folder, Is.EqualTo(folderId));
            Assert.That(itemRetrieved.InvType, Is.EqualTo(invType));
            Assert.That(itemRetrieved.AssetType, Is.EqualTo(assetType));
            Assert.That(itemRetrieved.Name, Is.EqualTo(itemName));
        }

        [Test]
        public void TestUpdateItem()
        {
            TestHelpers.InMethod();
//            TestHelpers.EnableLogging();

            string creatorId = TestHelpers.ParseTail(0x1).ToString();
            UUID ownerId = TestHelpers.ParseTail(0x2);
            UUID itemId = TestHelpers.ParseTail(0x10);
            UUID assetId = TestHelpers.ParseTail(0x20);
            int invType = (int)InventoryType.Animation;
            int assetType = (int)AssetType.Animation;
            string itemName = "item1";
            string itemName2 = "item2";

            IInventoryService xis = CreateXInventoryService();
            Assert.That(xis.CreateUserInventory(ownerId), Is.True);
            UUID folderId = xis.GetRootFolder(ownerId).ID;

            InventoryItemBase itemToStore
                = new InventoryItemBase(itemId, ownerId)
                {
                    CreatorIdentification = creatorId.ToString(),
                    AssetID = assetId,
                    Name = itemName,
                    Folder = folderId,
                    InvType = invType,
                    AssetType = assetType
                };

            Assert.That(xis.AddItem(itemToStore), Is.True);

            // Normal update
            itemToStore.Name = itemName2;

            Assert.That(xis.UpdateItem(itemToStore), Is.True);

            InventoryItemBase itemRetrieved = xis.GetItem(UUID.Zero, itemId);

            Assert.That(itemRetrieved, Is.Not.Null);
            Assert.That(itemRetrieved.Name, Is.EqualTo(itemName2));

            // Attempt to update properties that should never change
            string creatorId2 = TestHelpers.ParseTail(0x7).ToString();
            UUID ownerId2 = TestHelpers.ParseTail(0x8);
            UUID folderId2 = TestHelpers.ParseTail(0x70);
            int invType2 = (int)InventoryType.CallingCard;
            int assetType2 = (int)AssetType.CallingCard;
            string itemName3 = "item3";

            itemToStore.CreatorIdentification = creatorId2.ToString();
            itemToStore.Owner = ownerId2;
            itemToStore.Folder = folderId2;
            itemToStore.InvType = invType2;
            itemToStore.AssetType = assetType2;
            itemToStore.Name = itemName3;

            // An update that names another owner is refused
            Assert.That(xis.UpdateItem(itemToStore), Is.False);
            Assert.That(xis.GetItem(ownerId, itemId).Name, Is.EqualTo(itemName2));

            itemToStore.Owner = ownerId;
            Assert.That(xis.UpdateItem(itemToStore), Is.True);

            itemRetrieved = xis.GetItem(itemRetrieved.Owner, itemRetrieved.ID);

            Assert.That(itemRetrieved, Is.Not.Null);
            Assert.That(itemRetrieved.CreatorId, Is.EqualTo(creatorId));
            Assert.That(itemRetrieved.Owner, Is.EqualTo(ownerId));
            Assert.That(itemRetrieved.AssetID, Is.EqualTo(assetId));
            Assert.That(itemRetrieved.Folder, Is.EqualTo(folderId));
            Assert.That(itemRetrieved.InvType, Is.EqualTo(invType));
            Assert.That(itemRetrieved.AssetType, Is.EqualTo(assetType));
            Assert.That(itemRetrieved.Name, Is.EqualTo(itemName3));
        }

        private static readonly UUID m_ownerID = TestHelpers.ParseTail(0x2);
        private static readonly UUID m_otherID = TestHelpers.ParseTail(0x3);

        /// <summary>
        /// A service with an inventory for each of two users, and one item in the Objects folder of the first.
        /// </summary>
        private IInventoryService CreateForTwoUsers(out InventoryItemBase item)
        {
            IInventoryService xis = CreateXInventoryService();
            xis.CreateUserInventory(m_ownerID);
            xis.CreateUserInventory(m_otherID);

            item = new InventoryItemBase(TestHelpers.ParseTail(0x10), m_ownerID)
            {
                Name = "item1",
                AssetID = TestHelpers.ParseTail(0x20),
                AssetType = (int)AssetType.Object,
                InvType = (int)InventoryType.Object,
                Folder = xis.GetFolderForType(m_ownerID, FolderType.Object).ID,
                CreatorId = m_ownerID.ToString()
            };
            Assert.That(xis.AddItem(item), Is.True);
            return xis;
        }

        [Test]
        public void TestItemIsReadOnlyAsItsOwner()
        {
            TestHelpers.InMethod();
            IInventoryService xis = CreateForTwoUsers(out InventoryItemBase item);

            Assert.That(xis.GetItem(m_ownerID, item.ID), Is.Not.Null);
            Assert.That(xis.GetItem(m_otherID, item.ID), Is.Null);
            Assert.That(xis.GetFolder(m_otherID, item.Folder), Is.Null);
            Assert.That(xis.GetFolderItems(m_otherID, item.Folder), Is.Empty);
            Assert.That(xis.GetFolderContent(m_otherID, item.Folder).Items, Is.Empty);
            Assert.That(xis.GetFolderContent(m_ownerID, item.Folder).Items.Count, Is.EqualTo(1));

            // a caller that names nobody still reads by ID
            Assert.That(xis.GetItem(UUID.Zero, item.ID), Is.Not.Null);
        }

        [Test]
        public void TestItemIsMovedAndDeletedOnlyByItsOwner()
        {
            TestHelpers.InMethod();
            IInventoryService xis = CreateForTwoUsers(out InventoryItemBase item);

            InventoryItemBase move = new InventoryItemBase(item.ID, m_otherID) { Folder = xis.GetRootFolder(m_otherID).ID };
            Assert.That(xis.MoveItems(m_otherID, [move]), Is.False);
            Assert.That(xis.MoveItems(m_ownerID, [move]), Is.False, "into another user's folder");
            Assert.That(xis.DeleteItems(m_otherID, [item.ID]), Is.False);
            Assert.That(xis.DeleteItems(UUID.Zero, [item.ID]), Is.False);
            Assert.That(xis.GetItem(m_ownerID, item.ID).Folder, Is.EqualTo(item.Folder));

            move.Folder = xis.GetRootFolder(m_ownerID).ID;
            Assert.That(xis.MoveItems(m_ownerID, [move]), Is.True);
            Assert.That(xis.GetItem(m_ownerID, item.ID).Folder, Is.EqualTo(move.Folder));
            Assert.That(xis.DeleteItems(m_ownerID, [item.ID]), Is.True);
            Assert.That(xis.GetItem(m_ownerID, item.ID), Is.Null);
        }

        [Test]
        public void TestItemIsAddedOnlyToItsOwnersFolder()
        {
            TestHelpers.InMethod();
            IInventoryService xis = CreateForTwoUsers(out InventoryItemBase item);

            item.ID = TestHelpers.ParseTail(0x11);
            item.Folder = xis.GetRootFolder(m_otherID).ID;
            Assert.That(xis.AddItem(item), Is.False);
            item.Folder = TestHelpers.ParseTail(0x99);
            Assert.That(xis.AddItem(item), Is.False);
        }

        [Test]
        public void TestNewFolderCannotTakeAnotherUsersFolderID()
        {
            TestHelpers.InMethod();
            IInventoryService xis = CreateForTwoUsers(out InventoryItemBase item);

            InventoryFolderBase taken = new InventoryFolderBase(
                item.Folder, "taken", m_otherID, (short)FolderType.None, xis.GetRootFolder(m_otherID).ID, 1);
            Assert.That(xis.AddFolder(taken), Is.False);
            Assert.That(xis.UpdateFolder(taken), Is.False);
            Assert.That(xis.GetFolder(m_ownerID, item.Folder), Is.Not.Null);
        }

        [Test]
        public void TestFolderIsMovedPurgedAndDeletedOnlyByItsOwner()
        {
            TestHelpers.InMethod();
            IInventoryService xis = CreateForTwoUsers(out InventoryItemBase item);

            UUID trashID = xis.GetFolderForType(m_ownerID, FolderType.Trash).ID;
            InventoryFolderBase folder = new InventoryFolderBase(
                TestHelpers.ParseTail(0x30), "folder", m_ownerID, (short)FolderType.None, trashID, 1);
            Assert.That(xis.AddFolder(folder), Is.True);
            item.ID = TestHelpers.ParseTail(0x11);
            item.Folder = folder.ID;
            Assert.That(xis.AddItem(item), Is.True);

            Assert.That(xis.MoveFolder(new InventoryFolderBase(folder.ID, m_otherID) { ParentID = xis.GetRootFolder(m_otherID).ID }), Is.False);
            Assert.That(xis.PurgeFolder(new InventoryFolderBase(folder.ID, m_otherID)), Is.False);
            xis.DeleteFolders(m_otherID, [folder.ID]);
            Assert.That(xis.GetFolder(m_ownerID, folder.ID).ParentID, Is.EqualTo(trashID));
            Assert.That(xis.GetItem(m_ownerID, item.ID), Is.Not.Null);

            Assert.That(xis.PurgeFolder(new InventoryFolderBase(folder.ID, m_ownerID)), Is.True);
            Assert.That(xis.GetItem(m_ownerID, item.ID), Is.Null);
            xis.DeleteFolders(m_ownerID, [folder.ID]);
            Assert.That(xis.GetFolder(m_ownerID, folder.ID), Is.Null);
        }
    }
}
