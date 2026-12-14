/* Copyright (c) 2026 Legion Builds
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at https://mozilla.org/MPL/2.0/.
 */

using System.Data.SQLite;
using OpenMetaverse;
using OpenSim.Data.SQLite;
using OpenSim.Framework;
using Xunit;

namespace InWorldz.Phlox.Tests;

/// <summary>
/// Support tickets get sequential numbers (#1, #2, ...). A ticket keeps its number when it is updated, and tickets
/// filed before numbering existed are numbered in the order they were filed. Runs against the SQLite store; each test
/// uses its own database file.
/// </summary>
public class SupportTicketNumberTests
{
    private static string NewDb() =>
        "Data Source=" + Path.Combine(AppContext.BaseDirectory, "tickets-" + Guid.NewGuid().ToString("N") + ".db") + ";Version=3";

    private static SupportTicket NewTicket(string subject, DateTime created) => new SupportTicket
    {
        ID = UUID.Random(),
        UserId = UUID.Random(),
        UserName = "Resident",
        Category = "technical",
        Subject = subject,
        Message = "Something to look at, please.",
        Created = created,
        Updated = created
    };

    [Fact]
    public void NewTicketsAreNumberedInOrderAndKeepTheirNumberWhenUpdated()
    {
        var store = new SQLiteSupportTicketData(NewDb());
        DateTime t0 = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

        var a = NewTicket("first", t0);
        var b = NewTicket("second", t0.AddMinutes(1));
        var c = NewTicket("third", t0.AddMinutes(2));
        Assert.True(store.Store(a));
        Assert.True(store.Store(b));
        Assert.True(store.Store(c));
        Assert.Equal(new[] { 1, 2, 3 }, new[] { a.Number, b.Number, c.Number });

        // Admin status change: the queue loads the ticket and stores it again.
        var loaded = store.Get(b.ID);
        Assert.Equal(2, loaded.Number);
        loaded.Status = "closed";
        Assert.True(store.Store(loaded));
        Assert.Equal(2, store.Get(b.ID).Number);
        Assert.Equal("closed", store.Get(b.ID).Status);

        // A caller that stores an existing ticket without its number does not renumber it either.
        var again = NewTicket("first", t0);
        again.ID = a.ID;
        again.Status = "in_progress";
        Assert.True(store.Store(again));
        Assert.Equal(1, again.Number);
        Assert.Equal(1, store.Get(a.ID).Number);

        var d = NewTicket("fourth", t0.AddMinutes(3));
        Assert.True(store.Store(d));
        Assert.Equal(4, d.Number);

        Assert.Equal(new[] { 4, 3, 2, 1 }, store.GetAll(0, 10).Select(t => t.Number).OrderByDescending(n => n).ToArray());
        Assert.All(store.GetAll(0, 10), t => Assert.True(t.Number > 0));
    }

    [Fact]
    public void TicketsFiledBeforeNumberingAreNumberedInTheOrderTheyWereFiled()
    {
        string conn = NewDb();
        DateTime t0 = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        string idOld = UUID.Random().ToString(), idMid = UUID.Random().ToString(), idNew = UUID.Random().ToString();

        // A database as the version 1 schema left it, rows inserted out of filing order.
        using (var db = new SQLiteConnection(conn))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE migrations(name varchar(100), version int);" +
                "INSERT INTO migrations VALUES ('SupportTickets', 1);" +
                "CREATE TABLE support_tickets (ID varchar(36) NOT NULL PRIMARY KEY, UserId varchar(36) NOT NULL, " +
                "UserName varchar(255) NOT NULL, ContactEmail varchar(255) NOT NULL, Category varchar(32) NOT NULL, " +
                "Subject varchar(255) NOT NULL, Message text NOT NULL, Status varchar(20) NOT NULL DEFAULT 'open', " +
                "Created int NOT NULL, Updated int NOT NULL);";
            cmd.ExecuteNonQuery();
            foreach (var (id, created) in new[] { (idNew, t0.AddDays(2)), (idOld, t0), (idMid, t0.AddDays(1)) })
            {
                cmd.CommandText = "INSERT INTO support_tickets VALUES ('" + id + "', '" + UUID.Zero + "', 'Guest', 'g@example.org', " +
                                  "'other', 'old ticket', 'filed before numbering', 'open', " + Utils.DateTimeToUnixTime(created) +
                                  ", " + Utils.DateTimeToUnixTime(created) + ")";
                cmd.ExecuteNonQuery();
            }
        }

        var store = new SQLiteSupportTicketData(conn);
        Assert.Equal(1, store.Get(UUID.Parse(idOld)).Number);
        Assert.Equal(2, store.Get(UUID.Parse(idMid)).Number);
        Assert.Equal(3, store.Get(UUID.Parse(idNew)).Number);

        var next = NewTicket("after the upgrade", t0.AddDays(3));
        Assert.True(store.Store(next));
        Assert.Equal(4, next.Number);
    }

    [Fact]
    public void RepliesStayWithTheirTicketOldestFirst()
    {
        var store = new SQLiteSupportTicketData(NewDb());
        DateTime t0 = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var ticket = NewTicket("doors", t0);
        var other = NewTicket("other", t0);
        Assert.True(store.Store(ticket));
        Assert.True(store.Store(other));

        SupportTicketReply Reply(SupportTicket t, bool staff, string text, int minutes) => new SupportTicketReply
        {
            ID = UUID.Random(), TicketID = t.ID, AuthorID = UUID.Random(), AuthorName = staff ? "Staff Member" : "Resident",
            IsStaff = staff, Message = text, Created = t0.AddMinutes(minutes)
        };

        // Stored out of order on purpose.
        Assert.True(store.StoreReply(Reply(ticket, false, "still broken after relog? no, fixed", 30)));
        Assert.True(store.StoreReply(Reply(ticket, true, "were you in god mode?", 10)));
        Assert.True(store.StoreReply(Reply(other, true, "unrelated", 5)));

        var replies = store.GetReplies(ticket.ID);
        Assert.Equal(new[] { "were you in god mode?", "still broken after relog? no, fixed" }, replies.Select(r => r.Message).ToArray());
        Assert.Equal(new[] { true, false }, replies.Select(r => r.IsStaff).ToArray());
        Assert.Equal(t0.AddMinutes(10), replies[0].Created);
        Assert.Empty(store.GetReplies(UUID.Random()));
    }

    [Fact]
    public void TheQueueShowsTheMostRecentlyUpdatedOpenTicketsFirst()
    {
        var store = new SQLiteSupportTicketData(NewDb());
        DateTime t0 = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var older = NewTicket("older", t0);
        var newer = NewTicket("newer", t0.AddHours(1));
        var done = NewTicket("done", t0.AddHours(2));
        done.Status = "closed";
        Assert.True(store.Store(older));
        Assert.True(store.Store(newer));
        Assert.True(store.Store(done));
        Assert.Equal(new[] { "newer", "older", "done" }, store.GetAll(0, 10).Select(t => t.Subject).ToArray());

        // The resident answers the older ticket: it moves to the top.
        older.Updated = t0.AddHours(3);
        Assert.True(store.Store(older));
        Assert.Equal(new[] { "older", "newer", "done" }, store.GetAll(0, 10).Select(t => t.Subject).ToArray());
    }
}
