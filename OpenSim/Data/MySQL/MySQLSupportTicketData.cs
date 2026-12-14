using System;
using System.Collections.Generic;
using System.Data;
using System.Reflection;
using MySql.Data.MySqlClient;
using OpenMetaverse;
using OpenSim.Framework;

namespace OpenSim.Data.MySQL
{
    // Backing store for the WebInterface support ticket system - see
    // OpenSim.Data.ISupportTicketData for the design rationale.
    public class MySqlSupportTicketData : MySqlFramework, ISupportTicketData
    {
        protected virtual Assembly Assembly
        {
            get { return GetType().Assembly; }
        }

        public MySqlSupportTicketData(string connectionString)
                : base(connectionString)
        {
            m_connectionString = connectionString;

            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();
                Migration m = new Migration(dbcon, Assembly, "SupportTickets");
                m.Update();
                dbcon.Close();
            }
        }

        private const string Columns =
                "ID, UserId, UserName, ContactEmail, Category, Subject, Message, Status, Created, Updated, Number";

        public SupportTicket Get(UUID id)
        {
            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                using (MySqlCommand cmd = new MySqlCommand(
                        "SELECT " + Columns + " FROM support_tickets WHERE ID = ?ID", dbcon))
                {
                    cmd.Parameters.AddWithValue("?ID", id.ToString());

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

            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                using (MySqlCommand cmd = new MySqlCommand(
                        "SELECT " + Columns + " FROM support_tickets WHERE UserId = ?UserId " +
                        "ORDER BY Created DESC LIMIT ?start, ?count", dbcon))
                {
                    cmd.Parameters.AddWithValue("?UserId", userId.ToString());
                    cmd.Parameters.AddWithValue("?start", start < 0 ? 0 : start);
                    cmd.Parameters.AddWithValue("?count", count <= 0 ? 20 : count);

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

            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                using (MySqlCommand cmd = new MySqlCommand(
                        "SELECT " + Columns + " FROM support_tickets " +
                        "ORDER BY (Status = 'closed'), Updated DESC LIMIT ?start, ?count", dbcon))
                {
                    cmd.Parameters.AddWithValue("?start", start < 0 ? 0 : start);
                    cmd.Parameters.AddWithValue("?count", count <= 0 ? 50 : count);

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
            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                // An existing ticket keeps its Number. Not REPLACE INTO (that
                // deletes and re-inserts, so a new Number on every update) and
                // not ON DUPLICATE KEY UPDATE (InnoDB spends an AUTO_INCREMENT
                // value on each update, leaving gaps in the numbering).
                if (ticket.Number == 0)
                {
                    using (MySqlCommand find = new MySqlCommand(
                            "SELECT Number FROM support_tickets WHERE ID = ?ID", dbcon))
                    {
                        find.Parameters.AddWithValue("?ID", ticket.ID.ToString());
                        object existing = find.ExecuteScalar();
                        if (existing != null && !(existing is DBNull))
                            ticket.Number = Convert.ToInt32(existing);
                    }
                }

                bool isNew = ticket.Number == 0;
                string sql = isNew
                        ? "INSERT INTO support_tickets (ID, UserId, UserName, ContactEmail, Category, Subject, Message, Status, Created, Updated) " +
                          "VALUES (?ID, ?UserId, ?UserName, ?ContactEmail, ?Category, ?Subject, ?Message, ?Status, ?Created, ?Updated)"
                        : "UPDATE support_tickets SET UserId = ?UserId, UserName = ?UserName, ContactEmail = ?ContactEmail, " +
                          "Category = ?Category, Subject = ?Subject, Message = ?Message, Status = ?Status, " +
                          "Created = ?Created, Updated = ?Updated WHERE ID = ?ID";

                using (MySqlCommand cmd = new MySqlCommand(sql, dbcon))
                {
                    cmd.Parameters.AddWithValue("?ID", ticket.ID.ToString());
                    cmd.Parameters.AddWithValue("?UserId", ticket.UserId.ToString());
                    cmd.Parameters.AddWithValue("?UserName", ticket.UserName);
                    cmd.Parameters.AddWithValue("?ContactEmail", ticket.ContactEmail);
                    cmd.Parameters.AddWithValue("?Category", ticket.Category);
                    cmd.Parameters.AddWithValue("?Subject", ticket.Subject);
                    cmd.Parameters.AddWithValue("?Message", ticket.Message);
                    cmd.Parameters.AddWithValue("?Status", ticket.Status);
                    cmd.Parameters.AddWithValue("?Created", Utils.DateTimeToUnixTime(ticket.Created));
                    cmd.Parameters.AddWithValue("?Updated", Utils.DateTimeToUnixTime(ticket.Updated));

                    int rows = cmd.ExecuteNonQuery();
                    if (isNew && rows > 0)
                        ticket.Number = (int)cmd.LastInsertedId;
                    // An UPDATE that changes nothing reports 0 rows; the row is still there.
                    return isNew ? rows > 0 : true;
                }
            }
        }

        private const string ReplyColumns = "ID, TicketID, AuthorID, AuthorName, IsStaff, Message, Created";

        public List<SupportTicketReply> GetReplies(UUID ticketId)
        {
            List<SupportTicketReply> results = new List<SupportTicketReply>();

            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                using (MySqlCommand cmd = new MySqlCommand(
                        "SELECT " + ReplyColumns + " FROM support_ticket_replies WHERE TicketID = ?TicketID ORDER BY Created, ID", dbcon))
                {
                    cmd.Parameters.AddWithValue("?TicketID", ticketId.ToString());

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
            using (MySqlConnection dbcon = new MySqlConnection(m_connectionString))
            {
                dbcon.Open();

                using (MySqlCommand cmd = new MySqlCommand(
                        "INSERT INTO support_ticket_replies (" + ReplyColumns + ") " +
                        "VALUES (?ID, ?TicketID, ?AuthorID, ?AuthorName, ?IsStaff, ?Message, ?Created)", dbcon))
                {
                    cmd.Parameters.AddWithValue("?ID", reply.ID.ToString());
                    cmd.Parameters.AddWithValue("?TicketID", reply.TicketID.ToString());
                    cmd.Parameters.AddWithValue("?AuthorID", reply.AuthorID.ToString());
                    cmd.Parameters.AddWithValue("?AuthorName", reply.AuthorName);
                    cmd.Parameters.AddWithValue("?IsStaff", reply.IsStaff ? 1 : 0);
                    cmd.Parameters.AddWithValue("?Message", reply.Message);
                    cmd.Parameters.AddWithValue("?Created", Utils.DateTimeToUnixTime(reply.Created));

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
