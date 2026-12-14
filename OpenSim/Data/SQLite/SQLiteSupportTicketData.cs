using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Reflection;
using OpenMetaverse;
using OpenSim.Framework;

namespace OpenSim.Data.SQLite
{
    // Backing store for the WebInterface support ticket system - see
    // OpenSim.Data.ISupportTicketData for the design rationale.
    public class SQLiteSupportTicketData : ISupportTicketData
    {
        private readonly SQLiteConnection m_conn;

        protected virtual Assembly Assembly
        {
            get { return GetType().Assembly; }
        }

        public SQLiteSupportTicketData(string connectionString)
        {
            DllmapConfigHelper.RegisterAssembly(typeof(SQLiteConnection).Assembly);

            if (string.IsNullOrEmpty(connectionString))
                connectionString = "URI=file:RegionStore.db";

            m_conn = new SQLiteConnection(connectionString);
            m_conn.Open();

            Migration m = new Migration(m_conn, Assembly, "SupportTickets");
            m.Update();
        }

        private const string Columns =
                "ID, UserId, UserName, ContactEmail, Category, Subject, Message, Status, Created, Updated, Number";

        public SupportTicket Get(UUID id)
        {
            lock (this)
            {
                using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT " + Columns + " FROM support_tickets WHERE ID = :id", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":id", id.ToString()));

                    using (IDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                            return ReadItem(reader);
                    }
                }
            }

            return null;
        }

        public List<SupportTicket> GetByUser(UUID userId, int start, int count)
        {
            List<SupportTicket> results = new List<SupportTicket>();

            lock (this)
            {
                using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT " + Columns + " FROM support_tickets WHERE UserId = :userid " +
                        "ORDER BY Created DESC LIMIT :count OFFSET :start", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":userid", userId.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":start", start < 0 ? 0 : start));
                    cmd.Parameters.Add(new SQLiteParameter(":count", count <= 0 ? 20 : count));

                    using (IDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            results.Add(ReadItem(reader));
                    }
                }
            }

            return results;
        }

        public List<SupportTicket> GetAll(int start, int count)
        {
            List<SupportTicket> results = new List<SupportTicket>();

            lock (this)
            {
                using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT " + Columns + " FROM support_tickets " +
                        "ORDER BY (Status = 'closed'), Updated DESC LIMIT :count OFFSET :start", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":start", start < 0 ? 0 : start));
                    cmd.Parameters.Add(new SQLiteParameter(":count", count <= 0 ? 50 : count));

                    using (IDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            results.Add(ReadItem(reader));
                    }
                }
            }

            return results;
        }

        public bool Store(SupportTicket ticket)
        {
            lock (this)
            {
                // Keep an existing ticket's Number; a new ticket gets the next
                // one. INSERT OR REPLACE would re-create the row, so update
                // first and only insert when there was nothing to update.
                if (ticket.Number == 0)
                {
                    using (SQLiteCommand find = new SQLiteCommand(
                            "SELECT Number FROM support_tickets WHERE ID = :id", m_conn))
                    {
                        find.Parameters.Add(new SQLiteParameter(":id", ticket.ID.ToString()));
                        object existing = find.ExecuteScalar();
                        if (existing != null && !(existing is DBNull))
                            ticket.Number = Convert.ToInt32(existing);
                    }
                }
                if (ticket.Number == 0)
                {
                    using (SQLiteCommand next = new SQLiteCommand(
                            "SELECT COALESCE(MAX(Number), 0) + 1 FROM support_tickets", m_conn))
                        ticket.Number = Convert.ToInt32(next.ExecuteScalar());
                }

                using (SQLiteCommand cmd = new SQLiteCommand(
                        "INSERT OR REPLACE INTO support_tickets (" + Columns + ") " +
                        "VALUES (:id, :userid, :username, :email, :category, :subject, :message, :status, :created, :updated, :number)", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":id", ticket.ID.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":userid", ticket.UserId.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":username", ticket.UserName));
                    cmd.Parameters.Add(new SQLiteParameter(":email", ticket.ContactEmail));
                    cmd.Parameters.Add(new SQLiteParameter(":category", ticket.Category));
                    cmd.Parameters.Add(new SQLiteParameter(":subject", ticket.Subject));
                    cmd.Parameters.Add(new SQLiteParameter(":message", ticket.Message));
                    cmd.Parameters.Add(new SQLiteParameter(":status", ticket.Status));
                    cmd.Parameters.Add(new SQLiteParameter(":created", Utils.DateTimeToUnixTime(ticket.Created)));
                    cmd.Parameters.Add(new SQLiteParameter(":updated", Utils.DateTimeToUnixTime(ticket.Updated)));
                    cmd.Parameters.Add(new SQLiteParameter(":number", ticket.Number));

                    return cmd.ExecuteNonQuery() > 0;
                }
            }
        }

        private const string ReplyColumns = "ID, TicketID, AuthorID, AuthorName, IsStaff, Message, Created";

        public List<SupportTicketReply> GetReplies(UUID ticketId)
        {
            List<SupportTicketReply> results = new List<SupportTicketReply>();

            lock (this)
            {
                using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT " + ReplyColumns + " FROM support_ticket_replies WHERE TicketID = :ticket ORDER BY Created, ID", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":ticket", ticketId.ToString()));

                    using (IDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            results.Add(new SupportTicketReply
                            {
                                ID = UUID.Parse(reader.GetString(0)),
                                TicketID = UUID.Parse(reader.GetString(1)),
                                AuthorID = UUID.Parse(reader.GetString(2)),
                                AuthorName = reader.GetString(3),
                                IsStaff = Convert.ToInt32(reader.GetValue(4)) != 0,
                                Message = reader.GetString(5),
                                Created = Utils.UnixTimeToDateTime(Convert.ToUInt32(reader.GetValue(6)))
                            });
                    }
                }
            }

            return results;
        }

        public bool StoreReply(SupportTicketReply reply)
        {
            lock (this)
            {
                using (SQLiteCommand cmd = new SQLiteCommand(
                        "INSERT INTO support_ticket_replies (" + ReplyColumns + ") " +
                        "VALUES (:id, :ticket, :author, :authorname, :staff, :message, :created)", m_conn))
                {
                    cmd.Parameters.Add(new SQLiteParameter(":id", reply.ID.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":ticket", reply.TicketID.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":author", reply.AuthorID.ToString()));
                    cmd.Parameters.Add(new SQLiteParameter(":authorname", reply.AuthorName));
                    cmd.Parameters.Add(new SQLiteParameter(":staff", reply.IsStaff ? 1 : 0));
                    cmd.Parameters.Add(new SQLiteParameter(":message", reply.Message));
                    cmd.Parameters.Add(new SQLiteParameter(":created", Utils.DateTimeToUnixTime(reply.Created)));

                    return cmd.ExecuteNonQuery() > 0;
                }
            }
        }

        private static SupportTicket ReadItem(IDataReader reader)
        {
            return new SupportTicket
            {
                ID = UUID.Parse(reader.GetString(0)),
                UserId = UUID.Parse(reader.GetString(1)),
                UserName = reader.GetString(2),
                ContactEmail = reader.GetString(3),
                Category = reader.GetString(4),
                Subject = reader.GetString(5),
                Message = reader.GetString(6),
                Status = reader.GetString(7),
                Created = Utils.UnixTimeToDateTime(Convert.ToUInt32(reader.GetValue(8))),
                Updated = Utils.UnixTimeToDateTime(Convert.ToUInt32(reader.GetValue(9))),
                Number = Convert.ToInt32(reader.GetValue(10))
            };
        }
    }
}
