using System;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using log4net;
using Mono.Addins;
using Nini.Config;
using OpenMetaverse;
using OpenMetaverse.StructuredData;
using OpenSim.Framework.Servers.HttpServer;
using OpenSim.Region.Framework.Interfaces;
using OpenSim.Region.Framework.Scenes;
using Caps = OpenSim.Framework.Capabilities.Caps;
using System.Text;
using System.Linq;
using System.Collections.Specialized;
using System.Web;
using OpenSim.Framework;
using OpenSim.Services.Interfaces;
using OpenSim.Framework.Client;
using System.Net;

namespace OpenSim.Region.ClientStack.LindenCaps
{
    [Extension(Path = "/OpenSim/RegionModules", NodeName = "RegionModule", Id = "ExperienceModule")]
    public class ExperienceModule : IExperienceModule, ISharedRegionModule
    {
        private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        // Dictionary of Agent IDs, with a dictionary of experience permissions and their bools
        private Dictionary<UUID, Dictionary<UUID, bool>> m_ExperiencePermissions = new Dictionary<UUID, Dictionary<UUID, bool>>();

        private ExpiringCache<UUID, ExperienceInfo> m_ExperienceInfoCache = new ExpiringCache<UUID, ExperienceInfo>();

        private IExperienceService m_ExperienceService = null;

        protected Scene m_scene = null;

        private bool m_Enabled = false;

        private int CacheTimeout = 1 * 60;

        // Resident self-service experience creation. Fee is charged via
        // whichever IMoneyModule is active (Gloebit, DTLNSLMoneyModule, etc.),
        // so real-money-vs-local-currency is purely a consequence of which
        // economy module the operator has configured, not something this
        // code branches on.
        private int m_creationFee = 0;
        private int m_maxExperiencesPerResident = 3;

        public void Initialise(IConfigSource source)
        {
            IConfig config = source.Configs["Experience"];
            if (config == null)
                return;

            if (config != null && config.GetString("Enabled", "false") == "true")
            {
                m_Enabled = true;
            }

            if (!m_Enabled)
                return;

            m_creationFee = config.GetInt("CreationFee", m_creationFee);
            m_maxExperiencesPerResident = config.GetInt("MaxExperiencesPerResident", m_maxExperiencesPerResident);

            m_log.Info("[Experience] Plugin enabled!");
        }

        #region ISharedRegionModule

        public void AddRegion(Scene scene)
        {
            if (!m_Enabled)
                return;

            m_scene = scene;

            m_scene.EventManager.OnAvatarEnteringNewParcel += EventManager_OnAvatarEnteringNewParcel;
        }

        private void EventManager_OnAvatarEnteringNewParcel(ScenePresence avatar, int localLandID, UUID regionID)
        {
            UpdateScriptExperiencePerms(avatar, false, UUID.Zero);
        }

        public void RemoveRegion(Scene scene)
        {
            if (!m_Enabled)
                return;

            scene.EventManager.OnAvatarEnteringNewParcel -= EventManager_OnAvatarEnteringNewParcel;
            scene.EventManager.OnRegisterCaps -= RegisterCaps;
            scene.EventManager.OnNewClient -= OnNewClient;
            scene = null;
        }

        public void RegionLoaded(Scene scene)
        {
            if (!m_Enabled)
                return;

            m_ExperienceService = scene.RequestModuleInterface<IExperienceService>();
            if (m_ExperienceService == null)
            {
                m_log.Info("[EXPERIENCE]: Module disabled becuase IExperienceService was not found!");
                return;
            }


            scene.RegisterModuleInterface<IExperienceModule>(this);

            scene.EventManager.OnRegisterCaps += RegisterCaps;
            scene.EventManager.OnNewClient += OnNewClient;
        }

        private void OnNewClient(IClientAPI client)
        {
            m_ExperiencePermissions[client.AgentId] = m_ExperienceService.FetchExperiencePermissions(client.AgentId);
        }

        public void PostInitialise() {}

        public void Close() {}

        public string Name { get { return "ExperienceModule"; } }

        public Type ReplaceableInterface
        {
            get { return null; }
        }

        #endregion

        public void RegisterCaps(UUID agent, Caps caps)
        {
            caps.RegisterHandler("GetExperiences", new GetExperiencesGetHandler(agent, this));
            caps.RegisterHandler("GetAdminExperiences", new GetAdminExperiencesGetHandler(agent, this));
            caps.RegisterHandler("GetCreatorExperiences", new GetCreatorExperiencesGetHandler(agent, this));
            // GET lists owned experiences; POST (empty body) creates a new one -
            // matches the real SL viewer protocol, which uses this same
            // capability for both (see LLFloaterExperiences::sendPurchaseRequest).
            caps.RegisterSimpleHandler("AgentExperiences",
                new SimpleStreamHandler(string.Format("/caps/{0}", UUID.Random()), delegate (IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
                {
                    HandleAgentExperiences(httpRequest, httpResponse, agent);
                }));
            caps.RegisterHandler("GetExperienceInfo", new GetExperienceInfoGetHandler(agent, this));
            caps.RegisterHandler("IsExperienceAdmin", new IsExperienceAdminGetHandler(agent, this));
            caps.RegisterHandler("IsExperienceContributor", new IsExperienceContributorGetHandler(agent, this));
            caps.RegisterSimpleHandler("RegionExperiences",
                new SimpleStreamHandler(string.Format("/caps/{0}", UUID.Random()), delegate (IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
                {
                    HandleRegionExperiences(httpRequest, httpResponse, agent);
                }));
            caps.RegisterHandler("ExperienceQuery", new ExperienceQueryGetHandler(agent, this));
            caps.RegisterHandler("UpdateExperience", new UpdateExperiencePostHandler(agent, this));
            caps.RegisterHandler("GetMetadata", new GetMetadataPostHandler(agent, this, m_scene));
            caps.RegisterHandler("GroupExperiences", new GroupExperiencesGetHandler(agent, this));
            caps.RegisterHandler("FindExperienceByName", new FindExperienceByNameGetHandler(agent, this));

            caps.RegisterSimpleHandler("ExperiencePreferences",
                new SimpleStreamHandler(string.Format("/caps/{0}", UUID.Random()), delegate (IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
                {
                    HandleExperiencePreferences(httpRequest, httpResponse, agent);
                }));
        }


        private void HandleAgentExperiences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            switch (request.HttpMethod)
            {
                case "GET":
                    WriteAgentExperiencesResponse(response, agentID);
                    return;
                case "POST":
                    HandleCreateAgentExperience(response, agentID);
                    return;
                default:
                    response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    return;
            }
        }

        private void WriteAgentExperiencesResponse(IOSHttpResponse response, UUID agentID)
        {
            string response_str = "<llsd><map><key>experience_ids</key>";

            UUID[] agent_experiences = GetAgentExperiences(agentID);

            if (agent_experiences.Length > 0)
            {
                response_str += "<array>";

                foreach (UUID id in agent_experiences)
                    response_str += string.Format("<uuid>{0}</uuid>", id);

                response_str += "</array>";
            }
            else
            {
                response_str += "<undef />";
            }

            // Viewer only checks for this key's presence to decide whether to
            // enable the "Acquire an Experience" button - value is unused.
            if (CanCreateExperience(agentID))
            {
                response_str += "<key>purchase</key><map />";
            }

            response_str += "</map></llsd>";

            response.RawBuffer = Encoding.UTF8.GetBytes(response_str);
            response.StatusCode = (int)HttpStatusCode.OK;
        }

        private void HandleCreateAgentExperience(IOSHttpResponse response, UUID agentID)
        {
            if (!TryCreateExperience(agentID, out ExperienceInfo info, out string failureReason))
            {
                m_log.InfoFormat("[EXPERIENCE]: TryCreateExperience failed for {0}: {1}", agentID, failureReason);
                response.StatusCode = (int)HttpStatusCode.PaymentRequired;
                response.RawBuffer = Encoding.UTF8.GetBytes("<llsd><map><key>experience_ids</key><undef /></map></llsd>");
                return;
            }

            // Return the full updated owned-experiences list so the viewer can
            // detect the newly created element and open its edit profile.
            WriteAgentExperiencesResponse(response, agentID);
        }

        private void HandleExperiencePreferences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            switch (request.HttpMethod)
            {
                case "PUT":
                    HandlePutExperiencePreferences(request, response, agentID);
                    return;
                case "GET":
                    HandleGetExperiencePreferences(request, response, agentID);
                    return;
                case "DELETE":
                    HandleDeleteExperiencePreferences(request, response, agentID);
                    return;
                default:
                    {
                        response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                        return;
                    }
            }
        }

        private void HandleDeleteExperiencePreferences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            byte[] response_bytes = new byte[0];

            string[] split = request.Url.ToString().Split(new[] { request.UriPath.ToString() }, StringSplitOptions.None);

            if (split.Length == 2)
            {
                string key_str = split[1].StartsWith("?") ? split[1].Remove(0, 1) : split[1];

                UUID experience_id = UUID.Parse(key_str);

                ForgetExperiencePermissions(agentID, experience_id);

                string response_str = "<llsd><map><key>blocked</key><undef /><key>experiences</key><undef /></map></llsd>";

                response_bytes = Encoding.UTF8.GetBytes(response_str);
            }

            response.RawBuffer = response_bytes;
            response.StatusCode = (int)HttpStatusCode.OK;
        }

        private void HandleGetExperiencePreferences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            byte[] response_bytes = new byte[0];

            string[] split = request.Url.ToString().Split(new[] { request.UriPath.ToString() }, StringSplitOptions.None);

            if (split.Length == 2)
            {
                string key_str = split[1].StartsWith("?") ? split[1].Remove(0, 1) : split[1];

                UUID experience_id = UUID.Parse(key_str);

                ExperiencePermission experiencePermission = GetExperiencePermission(agentID, experience_id);

                string response_str = "<llsd><map><key>blocked</key><array>" +
                    (experiencePermission == ExperiencePermission.Blocked ? string.Format("<uuid>{0}</uuid>", experience_id) : "<undef />") +
                    "</array><key>experiences</key><array>" +
                    (experiencePermission == ExperiencePermission.Allowed ? string.Format("<uuid>{0}</uuid>", experience_id) : "<undef />") +
                    "</array></map></llsd>";

                response_bytes = Encoding.UTF8.GetBytes(response_str);
            }

            response.RawBuffer = response_bytes;
            response.StatusCode = (int)HttpStatusCode.OK;
        }

        // GET returns the current allowed/blocked/trusted estate lists; POST is the
        // Region/Estate > Experiences panel's Apply button, which sends the full
        // desired lists (llfloaterregioninfo.cpp's LLPanelRegionExperiences::sendUpdate).
        // That's separate from the per-item "estateexperiencedelta" UDP messages
        // EstateManagementModule already handles for individual add/remove clicks -
        // this cap was GET-only, so the POST had nowhere to go and Apply silently
        // failed to round-trip (per-item UDP deltas still persisted correctly, but
        // a full-list POST here always no-opped).
        private void HandleRegionExperiences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            switch (request.HttpMethod)
            {
                case "GET":
                    response.RawBuffer = Encoding.UTF8.GetBytes(BuildRegionExperiencesResponse());
                    response.StatusCode = (int)HttpStatusCode.OK;
                    return;
                case "POST":
                    HandleSetRegionExperiences(request, response, agentID);
                    return;
                default:
                    response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
                    return;
            }
        }

        private string BuildRegionExperiencesResponse()
        {
            UUID[] allowed = GetEstateAllowedExperiences();
            UUID[] key = GetEstateKeyExperiences();
            UUID[] blocked = GetEstateBlockedExperiences();

            string response_str = "<llsd><map><key>allowed</key>";
            if (allowed.Length > 0)
            {
                response_str += "<array>";
                foreach (UUID id in allowed)
                {
                    response_str += string.Format("<uuid>{0}</uuid>", id);
                }
                response_str += "</array>";
            }
            else response_str += "<undef />";

            // `default`/`disabled` stay omitted-shaped (neither is modeled; the panel
            // reads them conditionally, so undef/empty is the correct "not set" wire value).
            response_str += "<key>blocked</key>";
            if (blocked.Length > 0)
            {
                response_str += "<array>";
                foreach (UUID id in blocked)
                {
                    response_str += string.Format("<uuid>{0}</uuid>", id);
                }
                response_str += "</array>";
            }
            else response_str += "<undef />";

            response_str += "<key>default</key><uuid /><key>disabled</key><undef /><key>trusted</key>";

            if (key.Length > 0)
            {
                response_str += "<array>";
                foreach (UUID id in key)
                {
                    response_str += string.Format("<uuid>{0}</uuid>", id);
                }
                response_str += "</array>";
            }
            else response_str += "<undef />";

            response_str += "</map></llsd>";

            return response_str;
        }

        private void HandleSetRegionExperiences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            if (!m_scene.Permissions.CanIssueEstateCommand(agentID, false))
            {
                response.StatusCode = (int)HttpStatusCode.Forbidden;
                return;
            }

            OSDMap map = (OSDMap)OSDParser.DeserializeLLSDXml(request.InputStream);

            UUID[] ParseIds(string key)
            {
                if (!(map[key] is OSDArray arr))
                    return new UUID[0];
                return arr.Select(x => x.AsUUID()).ToArray();
            }

            UUID[] allowed = ParseIds("allowed");
            UUID[] blocked = ParseIds("blocked");
            UUID[] trusted = ParseIds("trusted");

            // Same per-list caps EstateManagementModule's estateexperiencedelta enforces
            // (blocked reuses the AllowedExperiences limit there too) - this writes the
            // same EstateSettings-backed storage, so the ceilings must match.
            if (allowed.Length > (int)Constants.EstateAccessLimits.AllowedExperiences)
                allowed = allowed.Take((int)Constants.EstateAccessLimits.AllowedExperiences).ToArray();
            if (trusted.Length > (int)Constants.EstateAccessLimits.KeyExperiences)
                trusted = trusted.Take((int)Constants.EstateAccessLimits.KeyExperiences).ToArray();
            if (blocked.Length > (int)Constants.EstateAccessLimits.AllowedExperiences)
                blocked = blocked.Take((int)Constants.EstateAccessLimits.AllowedExperiences).ToArray();

            EstateSettings es = m_scene.RegionInfo.EstateSettings;
            es.AllowedExperiences = allowed;
            es.KeyExperiences = trusted;
            es.BlockedExperiences = blocked;

            m_scene.EstateDataService.StoreEstateSettings(es);

            IEstateModule estateModule = m_scene.RequestModuleInterface<IEstateModule>();
            estateModule?.TriggerEstateInfoChange();

            response.RawBuffer = Encoding.UTF8.GetBytes(BuildRegionExperiencesResponse());
            response.StatusCode = (int)HttpStatusCode.OK;
        }

        private void HandlePutExperiencePreferences(IOSHttpRequest request, IOSHttpResponse response, UUID agentID)
        {
            OSDMap map = (OSDMap)OSDParser.DeserializeLLSDXml(request.InputStream);

            byte[] response_bytes = new byte[0];

            if (map.Keys.Count == 1)
            {
                string first_key = map.Keys.First();
                UUID experience_id = UUID.Parse(first_key);

                OSDMap m = (OSDMap)map[first_key];

                if (m.ContainsKey("permission"))
                {
                    bool allowed = m["permission"].AsString() == "Allow";

                    SetExperiencePermissions(agentID, experience_id, allowed);

                    string response_str = "<llsd><map><key>blocked</key><array>" +
                    (allowed == false ? string.Format("<uuid>{0}</uuid>", experience_id) : "<undef />") +
                        "</array><key>experiences</key><array>" +
                    (allowed ? string.Format("<uuid>{0}</uuid>", experience_id) : "<undef />") +
                        "</array></map></llsd>";

                    response_bytes = Encoding.UTF8.GetBytes(response_str);
                }
            }

            response.RawBuffer = response_bytes;
            response.StatusCode = (int)HttpStatusCode.OK;
        }

        #region IExperienceModule

        public ExperiencePermission GetExperiencePermission(UUID avatar_id, UUID experience_id)
        {
            if(m_ExperiencePermissions.ContainsKey(avatar_id))
            {
                if(m_ExperiencePermissions[avatar_id].ContainsKey(experience_id))
                {
                    return m_ExperiencePermissions[avatar_id][experience_id] ? ExperiencePermission.Allowed : ExperiencePermission.Blocked;
                }
            }
            return ExperiencePermission.None;
        }

        public bool SetExperiencePermissions(UUID avatar_id, UUID experience_id, bool allow)
        {
            bool updated = m_ExperienceService.UpdateExperiencePermissions(avatar_id, experience_id, allow ? ExperiencePermission.Allowed : ExperiencePermission.Blocked);
            if(updated)
            {
                if (m_ExperiencePermissions.ContainsKey(avatar_id) == false)
                    m_ExperiencePermissions.Add(avatar_id, new Dictionary<UUID, bool>());

                m_ExperiencePermissions[avatar_id][experience_id] = allow;

                if (!allow)
                {
                    ScenePresence scenePresence;
                    if (m_scene.TryGetScenePresence(avatar_id, out scenePresence))
                    {
                        UpdateScriptExperiencePerms(scenePresence, true, experience_id);
                    }
                }
            }
            return updated;
        }

        public bool ForgetExperiencePermissions(UUID avatar_id, UUID experience_id)
        {
            if (m_ExperiencePermissions.ContainsKey(avatar_id))
            {
                if (m_ExperiencePermissions[avatar_id].ContainsKey(experience_id))
                {
                    bool updated = m_ExperienceService.UpdateExperiencePermissions(avatar_id, experience_id, ExperiencePermission.None);
                    if(updated)
                    {
                        m_ExperiencePermissions[avatar_id].Remove(experience_id);
                    }
                    return updated;
                }
            }
            return false;
        }

        public UUID[] GetAllowedExperiences(UUID avatar_id)
        {
            if (m_ExperiencePermissions.ContainsKey(avatar_id))
            {
                List<UUID> allowed_experiences = new List<UUID>();
                foreach(var x in m_ExperiencePermissions[avatar_id])
                {
                    if(x.Value)
                    {
                        allowed_experiences.Add(x.Key);
                    }
                }
                return allowed_experiences.ToArray();
            }
            return new UUID[0];
        }

        public UUID[] GetBlockedExperiences(UUID avatar_id)
        {
            if (m_ExperiencePermissions.ContainsKey(avatar_id))
            {
                List<UUID> allowed_experiences = new List<UUID>();
                foreach (var x in m_ExperiencePermissions[avatar_id])
                {
                    if (x.Value == false)
                    {
                        allowed_experiences.Add(x.Key);
                    }
                }
                return allowed_experiences.ToArray();
            }
            return new UUID[0];
        }

        public UUID[] GetAgentExperiences(UUID agent_id)
        {
            return m_ExperienceService.GetAgentExperiences(agent_id);
        }

        public ExperienceInfo GetExperienceInfo(UUID experience_id, bool fetch)
        {
            if (!fetch && m_ExperienceInfoCache.Contains(experience_id))
            {
                return (ExperienceInfo)m_ExperienceInfoCache[experience_id];
            }

            ExperienceInfo[] infos = m_ExperienceService.GetExperienceInfos(new UUID[] { experience_id });
            if (infos.Length == 1)
            {
                m_ExperienceInfoCache.AddOrUpdate(experience_id, infos[0], CacheTimeout);
                return infos[0];
            }
            else return null;
        }

        public ExperienceInfo[] GetExperienceInfos(UUID[] experience_ids, bool fetch)
        {
            List<ExperienceInfo> infos = new List<ExperienceInfo>();
            List<UUID> missing = new List<UUID>();

            if (!fetch)
            {
                foreach (var key in experience_ids)
                {
                    ExperienceInfo info;
                    if (m_ExperienceInfoCache.TryGetValue(key, out info))
                    {
                        infos.Add(info);
                    }
                    else
                    {
                        missing.Add(key);
                    }
                }
            }
            else missing.AddRange(experience_ids);

            ExperienceInfo[] retrieved = m_ExperienceService.GetExperienceInfos(missing.ToArray());

            foreach(var info in retrieved)
            {
                m_ExperienceInfoCache.AddOrUpdate(info.public_id, info, CacheTimeout);
            }

            infos.AddRange(retrieved);

            return infos.ToArray();
        }

        public bool SetExperiencePermission(UUID avatar_id, UUID experience_id, ExperiencePermission perm)
        {
            if (perm == ExperiencePermission.None)
                ForgetExperiencePermissions(avatar_id, experience_id);
            else
                SetExperiencePermissions(avatar_id, experience_id, perm == ExperiencePermission.Allowed);
            return true;
        }

        public ExperienceInfo[] FindExperiencesByName(string query)
        {
            return m_ExperienceService.FindExperiencesByName(query);
        }

        public UUID[] GetGroupExperiences(UUID group_id)
        {
            return m_ExperienceService.GetGroupExperiences(group_id);
        }

        public ExperienceInfo UpdateExperienceInfo(ExperienceInfo info)
        {
            ExperienceInfo updated = m_ExperienceService.UpdateExperienceInfo(info);
            if(updated != null)
            {
                m_ExperienceInfoCache.AddOrUpdate(updated.public_id, updated, CacheTimeout);
            }
            return updated;
        }

        public bool CanCreateExperience(UUID agentID)
        {
            if (m_ExperienceService == null)
                return false;

            if (m_maxExperiencesPerResident <= 0)
                return true;

            return GetAgentExperiences(agentID).Length < m_maxExperiencesPerResident;
        }

        public bool TryCreateExperience(UUID agentID, out ExperienceInfo info, out string failureReason)
        {
            info = null;
            failureReason = string.Empty;

            if (m_ExperienceService == null)
            {
                failureReason = "Experience service is not available.";
                return false;
            }

            int existingCount = GetAgentExperiences(agentID).Length;
            if (m_maxExperiencesPerResident > 0 && existingCount >= m_maxExperiencesPerResident)
            {
                failureReason = string.Format("You may only own {0} experience(s).", m_maxExperiencesPerResident);
                return false;
            }

            if (m_creationFee > 0)
            {
                IMoneyModule money = m_scene?.RequestModuleInterface<IMoneyModule>();
                if (money == null)
                {
                    failureReason = "No currency module is active; cannot charge the creation fee.";
                    return false;
                }

                if (!money.AmountCovered(agentID, m_creationFee))
                {
                    failureReason = string.Format("Creating an experience costs {0}; insufficient funds.", m_creationFee);
                    return false;
                }

                UUID payTo = m_scene.RegionInfo.EstateSettings.EstateOwner;
                if (!money.MoveMoney(agentID, payTo, m_creationFee, MoneyTransactionType.GroupCreate, "Experience creation fee"))
                {
                    failureReason = "Payment for the experience creation fee failed.";
                    return false;
                }
            }

            ExperienceInfo new_info = new ExperienceInfo
            {
                public_id = UUID.Random(),
                owner_id = agentID
            };

            ExperienceInfo stored = UpdateExperienceInfo(new_info);
            if (stored == null)
            {
                failureReason = "Unable to create the experience.";
                return false;
            }

            info = stored;
            return true;
        }

        public UUID[] GetAdminExperiences(UUID agent_id)
        {
            var experiences = new List<UUID>();

            experiences.AddRange(GetAgentExperiences(agent_id));

            List<UUID> groups = new List<UUID>();

            var presence = m_scene.GetScenePresence(agent_id);
            if(presence != null)
            {
                var powers = presence.ControllingClient.GetGroupPowers();
                foreach(var pair in powers)
                {
                    if((pair.Value & (ulong)GroupPowers.ExperienceAdmin) != 0)
                    {
                        groups.Add(pair.Key);
                    }
                }
            }

            if (groups.Count == 0)
                return experiences.ToArray();

            var fetched_groups = m_ExperienceService.GetExperiencesForGroups(groups.ToArray());
            return experiences.Union(fetched_groups).ToArray();
        }

        public UUID[] GetConributorExperiences(UUID agent_id)
        {
            var experiences = new List<UUID>();

            experiences.AddRange(GetAgentExperiences(agent_id));

            List<UUID> groups = new List<UUID>();

            var presence = m_scene.GetScenePresence(agent_id);
            if (presence != null)
            {
                var powers = presence.ControllingClient.GetGroupPowers();
                foreach (var pair in powers)
                {
                    if ((pair.Value & (ulong)GroupPowers.ExperienceCreator) != 0)
                    {
                        groups.Add(pair.Key);
                    }
                }
            }

            if (groups.Count == 0)
                return experiences.ToArray();

            var fetched_groups = m_ExperienceService.GetExperiencesForGroups(groups.ToArray());
            return experiences.Union(fetched_groups).ToArray();
        }

        public bool IsExperienceAdmin(UUID agent_id, UUID experience_id)
        {
            ExperienceInfo info = GetExperienceInfo(experience_id, true);
            // Guard an unresolved experience (unknown id) so callers get a clean false
            // rather than an NRE on info.owner_id below.
            if (info == null || agent_id == UUID.Zero)
                return false;
            if (info.owner_id == agent_id)
                return true;

            if(info.group_id != UUID.Zero)
            {
                var presence = m_scene.GetScenePresence(agent_id);
                if (presence != null)
                {
                    var powers = presence.ControllingClient.GetGroupPowers(info.group_id);
                    if ((powers & (ulong)GroupPowers.ExperienceAdmin) != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool IsExperienceContributor(UUID agent_id, UUID experience_id)
        {
            ExperienceInfo info = GetExperienceInfo(experience_id, true);
            // Same unresolved-experience guard as IsExperienceAdmin.
            if (info == null || agent_id == UUID.Zero)
                return false;
            if (info.owner_id == agent_id)
                return true;

            if (info.group_id != UUID.Zero)
            {
                var presence = m_scene.GetScenePresence(agent_id);
                if (presence != null)
                {
                    var powers = presence.ControllingClient.GetGroupPowers(info.group_id);
                    if ((powers & (ulong)GroupPowers.ExperienceCreator) != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public UUID[] GetEstateAllowedExperiences()
        {
            return m_scene.RegionInfo.EstateSettings.AllowedExperiences;
        }

        public UUID[] GetEstateKeyExperiences()
        {
            return m_scene.RegionInfo.EstateSettings.KeyExperiences;
        }

        public UUID[] GetEstateBlockedExperiences()
        {
            return m_scene.RegionInfo.EstateSettings.BlockedExperiences;
        }


        // These need to be added to the existing AccessList enum!
        public const int ACCESS_LIST_ALLOWED = 8;

        /// <summary>
        /// Ends the Experience grants the avatar gave that may no longer stand. via_agent is true when the avatar
        /// blocked blockedExperience (SL: experience_permissions_denied is raised when "The agent has blocked the
        /// experience from the experience profile"), false when the avatar entered a new parcel.
        /// </summary>
        private void UpdateScriptExperiencePerms(ScenePresence avatar, bool via_agent, UUID blockedExperience)
        {
            var scene = avatar.Scene;
            var engines = scene.RequestModuleInterfaces<IScriptModule>();
            var land = scene.LandChannel.GetLandObject(avatar.AbsolutePosition);

            var estate_experiences = scene.RegionInfo.EstateSettings.AllowedExperiences.Union(scene.RegionInfo.EstateSettings.KeyExperiences);

            var parcel_experiences = land.LandData.ParcelAccessList.Where(x => (int)x.Flags == ACCESS_LIST_ALLOWED).Select(x => x.AgentID);

            var agent_allowed = m_ExperiencePermissions.ContainsKey(avatar.UUID) ? m_ExperiencePermissions[avatar.UUID].Where(x => x.Value == true).Select(x => x.Key) : Enumerable.Empty<UUID>();

            var allowed = estate_experiences.Union(parcel_experiences).Where(x => agent_allowed.Contains(x)).ToHashSet();

            scene.ForEachSOG(sog =>
            {
                sog.ForEachPart(part =>
                {
                    foreach (TaskInventoryItem item in part.Inventory.GetInventoryItems())
                    {
                        // Todo: fix the enum and make a constant for the perm mask
                        if (item.PermsMask == 408628 && item.PermsGranter == avatar.UUID)
                        {
                            if (!allowed.Contains(item.ExperienceID))
                                EndExperienceGrant(scene, engines, part, item, avatar.UUID, via_agent);
                        }
                        // A block ends every grant the avatar gave to a script of the blocked Experience, whatever mask
                        // the script engine recorded for it: the item carries no other mark of an Experience grant.
                        // (Tranquillity #243.)
                        else if (via_agent && blockedExperience != UUID.Zero && item.ExperienceID == blockedExperience &&
                            item.PermsGranter == avatar.UUID && item.PermsMask != 0)
                        {
                            EndExperienceGrant(scene, engines, part, item, avatar.UUID, via_agent);
                        }
                    }
                });
            });

            // [Confluence] Tranquillity #621: a shared module receives parcel events from every scene in the process.
            // The presence owns the ordered snapshot, including temporary attachments.
            foreach (var attachment in avatar.GetAttachments())
            {
                if (attachment.AttachedExperienceID != UUID.Zero && !allowed.Contains(attachment.AttachedExperienceID))
                    scene.AttachmentsModule?.DetachSingleAttachmentToInv(avatar, attachment);
            }
        }

        private static void EndExperienceGrant(Scene scene, IScriptModule[] engines, SceneObjectPart part, TaskInventoryItem item, UUID agent, bool via_agent)
        {
            // I've decided to just hard code the ints rather than include Shared.Api.Runtime in LindenCaps
            int reason = via_agent ? 4 /*ScriptBaseClass.XP_ERROR_NOT_PERMITTED*/ : 17 /*ScriptBaseClass.XP_ERROR_NOT_PERMITTED_LAND*/;
            int revokedMask = item.PermsMask;

            item.PermsGranter = UUID.Zero;
            item.PermsMask = 0;

            foreach (var e in engines)
            {
                e.PostScriptEvent(item.ItemID, "experience_permissions_denied", new Object[] {
                    agent.ToString(),
                    reason
                });
            }

            scene.EventManager.TriggerExperiencePermissionsRevoked(part.UUID, item.ItemID, agent, item.ExperienceID, revokedMask, reason);
        }

        public bool IsExperienceEnabled(UUID experience_id)
        {
            ExperienceInfo info = GetExperienceInfo(experience_id, false);
            if(info != null)
            {
                return (info.properties & (int)(ExperienceFlags.Disabled | ExperienceFlags.Suspended)) == 0;
            }
            return false;
        }

        public string GetKeyValue(UUID experience, string key)
        {
            return m_ExperienceService.GetKeyValue(experience, key);
        }

        public string CreateKeyValue(UUID experience, string key, string value)
        {
            return m_ExperienceService.CreateKeyValue(experience, key, value);
        }

        public string UpdateKeyValue(UUID experience, string key, string val, bool check, string original)
        {
            return m_ExperienceService.UpdateKeyValue(experience, key, val, check, original);
        }

        public string DeleteKey(UUID experience, string key)
        {
            return m_ExperienceService.DeleteKey(experience, key);
        }

        public int GetKeyCount(UUID experience)
        {
            return m_ExperienceService.GetKeyCount(experience);
        }

        public string[] GetKeys(UUID experience, int start, int count)
        {
            return m_ExperienceService.GetKeys(experience, start, count);
        }

        public int GetSize(UUID experience)
        {
            return m_ExperienceService.GetSize(experience);
        }

        #endregion
    }

    #region Cap HTTP Handlers

    public class FindExperienceByNameGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public FindExperienceByNameGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public FindExperienceByNameGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            //m_log.InfoFormat("[EXPERIENCE] FindExperienceByName path = {0}", path);

            NameValueCollection query = HttpUtility.ParseQueryString(httpRequest.Url.Query);

            string query_str = query.Get("query") ?? string.Empty;

            // Pagination. The picker's `page` param is 1-BASED: it sends page=1 for the
            // first search and clamps to >=1 client-side. Treating it as 0-based (or not
            // handling it at all) drops every result on some viewer versions. Clamp <1 to
            // page one; page_size defaults 30.
            int page = 0, page_size = 30;
            int.TryParse(query.Get("page"), out page);
            if (!int.TryParse(query.Get("page_size"), out page_size) || page_size <= 0) page_size = 30;
            if (page < 1) page = 1;

            ExperienceInfo[] results = m_ExperienceModule.FindExperiencesByName(query_str)
                ?? new ExperienceInfo[0];
            int start = (page - 1) * page_size;
            int end = start + page_size;
            if (end > results.Length) end = results.Length;
            bool hasNext = results.Length > page * page_size;

            string new_str = "<?xml version=\"1.0\" ?><llsd><map><key>experience_keys</key><array>";

            for (int i = start; i < end; i++)
            {
                ExperienceInfo info = results[i];
                string extended_meta = string.Format("<llsd><map><key>logo</key><uuid>{0}</uuid><key>marketplace</key>{1}</map></llsd>", info.logo, info.marketplace != string.Empty ? string.Format("<string>{0}</string>", info.marketplace) : "<string />");

                new_str += string.Format("<map>" +
                    "<key>public_id</key><uuid>{0}</uuid>" +
                    "<key>description</key><string>{1}</string>" +
                    "<key>name</key><string>{2}</string>" +
                    "<key>quota</key><integer>{9}</integer>" +
                    "<key>slurl</key><string>{6}</string>" +
                    "<key>maturity</key><integer>{7}</integer>" +
                    "<key>expiration</key><integer>600</integer>" +
                    "<key>extended_metadata</key><string>{5}</string>" +
                    "<key>group_id</key><uuid>{3}</uuid>" +
                    "<key>properties</key><integer>{8}</integer>" +
                    "<key>agent_id</key><uuid>{4}</uuid>" +
                    "</map>", info.public_id, info.description, info.name, info.group_id, info.owner_id, HttpUtility.HtmlEncode(extended_meta), info.slurl, info.maturity, info.properties, info.quota);
            }

            new_str += "</array>";

            // The picker enables its page buttons purely on the PRESENCE of these keys and
            // re-requests via ?page=N±1; the values are never dereferenced, but real re-query
            // URLs are emitted for correctness.
            string basePath = httpRequest.Url.AbsolutePath;
            if (hasNext)
                new_str += string.Format("<key>next_page_url</key><string>{0}</string>",
                    HttpUtility.HtmlEncode(PageUrl(basePath, query_str, page + 1, page_size)));
            if (page > 1)
                new_str += string.Format("<key>previous_page_url</key><string>{0}</string>",
                    HttpUtility.HtmlEncode(PageUrl(basePath, query_str, page - 1, page_size)));

            new_str += "</map></llsd>";

            return Encoding.UTF8.GetBytes(new_str);
        }

        private static string PageUrl(string basePath, string query, int page, int pageSize)
        {
            return (basePath ?? string.Empty) + "?page=" + page + "&page_size=" + pageSize +
                   "&query=" + Uri.EscapeDataString(query ?? string.Empty);
        }
    }

    public class GroupExperiencesGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public GroupExperiencesGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public GroupExperiencesGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            string response_str = "<llsd><map><key>experience_ids</key><array>";

            if (httpRequest.Query.ContainsKey(""))
            {
                UUID group_id = UUID.Parse(httpRequest.Query[""].ToString());

                UUID[] experiences = m_ExperienceModule.GetGroupExperiences(group_id);

                foreach(UUID id in experiences)
                {
                    response_str += string.Format("<uuid>{0}</uuid>", id);
                }
            }

            response_str += "</array></map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class GetMetadataPostHandler : ReadBaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;
        private Scene m_Scene = null;

        public GetMetadataPostHandler(UUID agent_id, IExperienceModule experienceModule, Scene scene)
            : this(string.Format("/caps/{0}", UUID.Random()),agent_id, experienceModule, scene)
        {

        }

        public GetMetadataPostHandler(string path, UUID agent_id, IExperienceModule experienceModule, Scene scene)
            : base("POST", path)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
            m_Scene = scene;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            byte[] data = ReadFully(request);

            //m_log.InfoFormat("[EXPERIENCE] GetMetadata == {0}", Encoding.UTF8.GetString(data));

            OSDMap map = (OSDMap)OSDParser.DeserializeLLSDXml(data);

            UUID object_id = UUID.Zero;
            UUID item_id = UUID.Zero;

            OSD object_id_osd = null;
            if (map.TryGetValue("object-id", out object_id_osd))
            {
                object_id = object_id_osd.AsUUID();
            }

            OSD item_id_osd = null;
            if(map.TryGetValue("item-id", out item_id_osd))
            {
                item_id = item_id_osd.AsUUID();
            }


            SceneObjectPart scene_object = m_Scene.GetSceneObjectPart(object_id);

            if(scene_object != null)
            {
                TaskInventoryItem inv_item = scene_object.Inventory.GetInventoryItem(item_id);

                if(inv_item != null)
                {
                    string response_str = "<llsd><map>";

                    // todo: iterate over fields and add the requested ones
                    if (inv_item.ExperienceID != UUID.Zero)
                    {
                        response_str += string.Format("<key>experience</key><uuid>{0}</uuid>", inv_item.ExperienceID);
                    }
                    response_str += "</map></llsd>";

                    return Encoding.UTF8.GetBytes(response_str);
                }
            }

            return Encoding.UTF8.GetBytes("<llsd><undef/></llsd>");
        }
    }

    public class UpdateExperiencePostHandler : ReadBaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;
        
        public UpdateExperiencePostHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {

        }

        public UpdateExperiencePostHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("POST", path)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            byte[] read = ReadFully(request);

            OSDMap experience = (OSDMap)OSDParser.Deserialize(read);

            UUID public_id = experience["public_id"].AsUUID();
            UUID group_id = experience["group_id"].AsUUID();
            string name = experience["name"].AsString();
            string desc = experience["description"].AsString();
            string slurl = experience["slurl"].AsString();
            string metadata = experience["extended_metadata"].AsString();
            int maturity = experience["maturity"].AsInteger();
            int properties = experience["properties"].AsInteger();

            // 42 = adult, 21 = mature, 13 = general
            if (maturity != 42 && maturity != 13)
                maturity = 21;

            string decoded_meta = HttpUtility.HtmlDecode(metadata);

            OSDMap extended = (OSDMap)OSDParser.Deserialize(decoded_meta);

            UUID logo = extended["logo"].AsUUID();
            string marketplace = extended["marketplace"].AsString();

            ExperienceInfo currentInfo = m_ExperienceModule.GetExperienceInfo(public_id);

            bool is_admin;
            if (public_id == UUID.Zero || currentInfo == null)
            {
                // No existing experience referenced - the viewer is asking to
                // create a new one (resident self-service, matching real SL).
                if (!m_ExperienceModule.TryCreateExperience(m_AgentID, out currentInfo, out string failureReason))
                {
                    //m_log.InfoFormat("[EXPERIENCE] TryCreateExperience failed for {0}: {1}", m_AgentID, failureReason);
                    httpResponse.StatusCode = (int)HttpStatusCode.PaymentRequired;
                    return Encoding.UTF8.GetBytes("<llsd><map><key>experience_keys</key><array /></map></llsd>");
                }

                is_admin = true;
            }
            else
            {
                is_admin = m_ExperienceModule.IsExperienceAdmin(m_AgentID, public_id);
            }

            if(is_admin)
            {
                currentInfo.name = name;
                currentInfo.description = desc;

                // Group field is owner-only: any experience administrator may edit every
                // other field, but only the experience OWNER may change its group.
                // Previously any admin could reassign it.
                if (group_id != currentInfo.group_id)
                {
                    if (currentInfo.owner_id == m_AgentID)
                        currentInfo.group_id = group_id;
                    // else: admin-but-not-owner -> keep the existing group (change ignored).
                }

                if (slurl != "last")
                    currentInfo.slurl = slurl;

                currentInfo.marketplace = marketplace;
                currentInfo.logo = logo;
                currentInfo.maturity = maturity;

                if((properties & (int)ExperienceFlags.Disabled) != 0)
                {
                    currentInfo.properties |= (int)ExperienceFlags.Disabled;
                }
                else
                {
                    currentInfo.properties &= ~(int)ExperienceFlags.Disabled;
                }

                // The viewer's editor also toggles PROPERTY_PRIVATE (the "Private" checkbox,
                // llfloaterexperienceprofile.cpp's BTN_PRIVATE) alongside Disabled - was only
                // merging Disabled, so a resident's Private toggle was silently dropped.
                if((properties & (int)ExperienceFlags.Private) != 0)
                {
                    currentInfo.properties |= (int)ExperienceFlags.Private;
                }
                else
                {
                    currentInfo.properties &= ~(int)ExperienceFlags.Private;
                }

                var updated_info = m_ExperienceModule.UpdateExperienceInfo(currentInfo);
                if(updated_info != null)
                {
                    currentInfo = updated_info;
                }
            }

            string extended_meta = string.Format("<llsd><map><key>logo</key><uuid>{0}</uuid><key>marketplace</key>{1}</map></llsd>", currentInfo.logo, currentInfo.marketplace != string.Empty ? string.Format("<string>{0}</string>", currentInfo.marketplace) : "<string />");

            string response_str = string.Format("<llsd><map><key>experience_keys</key><array><map>" +
                "<key>public_id</key><uuid>{0}</uuid>" +
                "<key>description</key><string>{1}</string>" +
                "<key>name</key><string>{2}</string>" +
                "<key>quota</key><integer>{9}</integer>" +
                "<key>slurl</key><string>{6}</string>" +
                "<key>maturity</key><integer>{7}</integer>" +
                "<key>expiration</key><integer>600</integer>" +
                "<key>extended_metadata</key><string>{5}</string>" +
                "<key>group_id</key><uuid>{3}</uuid>" +
                "<key>properties</key><integer>{8}</integer>" +
                "<key>agent_id</key><uuid>{4}</uuid>" +
                "</map></array></map></llsd>", 
                currentInfo.public_id, currentInfo.description, 
                currentInfo.name, currentInfo.group_id, currentInfo.owner_id, 
                HttpUtility.HtmlEncode(extended_meta), currentInfo.slurl, currentInfo.maturity, currentInfo.properties, currentInfo.quota);

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class IsExperienceContributorGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;
        
        public IsExperienceContributorGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public IsExperienceContributorGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            bool is_contributor = false;
            
            if (httpRequest.Query.ContainsKey("experience_id"))
            {
                UUID experience_id;
                if(UUID.TryParse(httpRequest.Query["experience_id"].ToString(), out experience_id))
                {
                    is_contributor = m_ExperienceModule.IsExperienceContributor(m_AgentID, experience_id);
                }
            }

            string response_str = "<?xml version=\"1.0\" ?><llsd><map><key>status</key><boolean>" + (is_contributor ? "true" : "false") + "</boolean></map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class IsExperienceAdminGetHandler : BaseStreamHandler
    {
        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public IsExperienceAdminGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public IsExperienceAdminGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            bool is_admin = false;

            if (httpRequest.Query.ContainsKey("experience_id"))
            {
                UUID experience_id;
                if (UUID.TryParse(httpRequest.Query["experience_id"].ToString(), out experience_id))
                {
                    is_admin = m_ExperienceModule.IsExperienceAdmin(m_AgentID, experience_id);
                }
            }

            string response_str = "<?xml version=\"1.0\" ?><llsd><map><key>status</key><boolean>" + (is_admin ? "true" : "false") + "</boolean></map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    // Backs the viewer's periodic re-check of experience-pushed EEP environments
    // (llSetAgentEnvironment/llReplaceAgentEnvironment): "of these active
    // experience-pushed environments, which are still valid for me?" so it can
    // clear any whose grant has since been revoked. Request:
    // GET .../ExperienceQuery?parcelid=<id>&experiences=<uuid>,<uuid>,...
    // Response: <llsd><map><key>experiences</key><map><key>{uuid}</key>
    //     <boolean>true|false</boolean>...</map></map></llsd>
    // Mirrors the exact same permission check llSetAgentEnvironment/
    // llReplaceAgentEnvironment gate the push on (GetExperiencePermission ==
    // Allowed) - parcelid isn't otherwise used, since the push-side check is
    // agent-trust-only, not parcel-scoped.
    public class ExperienceQueryGetHandler : BaseStreamHandler
    {
        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public ExperienceQueryGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public ExperienceQueryGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            NameValueCollection query = HttpUtility.ParseQueryString(httpRequest.Url.Query);

            string experiencesParam = query.Get("experiences") ?? string.Empty;

            string response_str = "<?xml version=\"1.0\" ?><llsd><map><key>experiences</key><map>";

            foreach (string idStr in experiencesParam.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!UUID.TryParse(idStr.Trim(), out UUID experienceID))
                    continue;

                bool stillValid = m_ExperienceModule.GetExperiencePermission(m_AgentID, experienceID) == ExperiencePermission.Allowed;
                response_str += string.Format("<key>{0}</key><boolean>{1}</boolean>", experienceID, stillValid ? "true" : "false");
            }

            response_str += "</map></map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class GetExperienceInfoGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;
        public GetExperienceInfoGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public GetExperienceInfoGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            //m_log.InfoFormat("[EXPERIENCE] GetExperienceInfo request on {0}", path);

            NameValueCollection query = HttpUtility.ParseQueryString(httpRequest.Url.Query);
            string[] ids = query.GetValues("public_id");
            //m_log.InfoFormat("[EXPERIENCE] GetExperienceInfo public_ids = {0}", string.Join(", ", ids));

            string response_str = "<?xml version=\"1.0\" ?><llsd><map><key>experience_keys</key><array>";

            foreach (string id in ids)
            {
                UUID experience_id = UUID.Parse(id);

                ExperienceInfo info = m_ExperienceModule.GetExperienceInfo(experience_id);

                if (info != null)
                {
                    // Was hardcoding an EMPTY marketplace (dropping info.marketplace), so the
                    // profile floater's Marketplace panel never showed a store link. Emit the
                    // real value like the Find/Update handlers do.
                    string extended_meta = string.Format("<llsd><map><key>logo</key><uuid>{0}</uuid><key>marketplace</key>{1}</map></llsd>", info.logo, info.marketplace != string.Empty ? string.Format("<string>{0}</string>", info.marketplace) : "<string />");

                    response_str += string.Format("<map>" +
                        "<key>public_id</key><uuid>{0}</uuid>" +
                        "<key>description</key><string>{1}</string>" +
                        "<key>name</key><string>{2}</string>" +
                        "<key>quota</key><integer>{9}</integer>" +
                        "<key>slurl</key><string>{6}</string>" +
                        "<key>maturity</key><integer>{7}</integer>" +
                        "<key>expiration</key><integer>600</integer>" +
                        "<key>extended_metadata</key><string>{5}</string>" +
                        "<key>group_id</key><uuid>{3}</uuid>" +
                        "<key>properties</key><integer>{8}</integer>" +
                        "<key>agent_id</key><uuid>{4}</uuid>" +
                        "</map>", info.public_id, info.description, info.name, info.group_id, info.owner_id, HttpUtility.HtmlEncode(extended_meta), info.slurl, info.maturity, info.properties, info.quota);
                }
            }

            response_str += "</array></map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class GetCreatorExperiencesGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public GetCreatorExperiencesGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public GetCreatorExperiencesGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            //m_log.InfoFormat("[EXPERIENCE] GetCreatorExperiences request on {0}", path);

            string response_str = "<llsd><map><key>experience_ids</key>";

            UUID[] agent_experiences = m_ExperienceModule.GetConributorExperiences(m_AgentID);

            if (agent_experiences.Length > 0)
            {
                response_str += "<array>";

                foreach (UUID id in agent_experiences)
                    response_str += string.Format("<uuid>{0}</uuid>", id);

                response_str += "</array>";
            }
            else
            {
                response_str += "<undef />";
            }

            response_str += "</map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class GetAdminExperiencesGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public GetAdminExperiencesGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public GetAdminExperiencesGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            //m_log.InfoFormat("[EXPERIENCE] GetAdminExperiences request on {0}", path);

            string response_str = "<llsd><map><key>experience_ids</key>";

            UUID[] agent_experiences = m_ExperienceModule.GetAdminExperiences(m_AgentID);

            if (agent_experiences.Length > 0)
            {
                response_str += "<array>";

                foreach (UUID id in agent_experiences)
                    response_str += string.Format("<uuid>{0}</uuid>", id);

                response_str += "</array>";
            }
            else
            {
                response_str += "<undef />";
            }

            response_str += "</map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    public class GetExperiencesGetHandler : BaseStreamHandler
    {
        //private static readonly ILog m_log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private UUID m_AgentID = UUID.Zero;
        private IExperienceModule m_ExperienceModule = null;

        public GetExperiencesGetHandler(UUID agent_id, IExperienceModule experienceModule)
            : this(string.Format("/caps/{0}", UUID.Random()), agent_id, experienceModule)
        {
        }

        public GetExperiencesGetHandler(string path, UUID agent_id, IExperienceModule experienceModule)
            : base("GET", path, null, null)
        {
            m_AgentID = agent_id;
            m_ExperienceModule = experienceModule;
        }

        protected override byte[] ProcessRequest(string path, Stream request, IOSHttpRequest httpRequest, IOSHttpResponse httpResponse)
        {
            //m_log.InfoFormat("[EXPERIENCE] GetExperiences request on {0}", path);

            string response_str = "<llsd><map><key>blocked</key>";

            UUID[] allowed = m_ExperienceModule.GetAllowedExperiences(m_AgentID);
            UUID[] blocked = m_ExperienceModule.GetBlockedExperiences(m_AgentID);

            if(blocked.Length > 0)
            {
                response_str += "<array>";

                foreach (UUID id in blocked)
                    response_str += string.Format("<uuid>{0}</uuid>", id);

                response_str += "</array>";
            }
            else
            {
                response_str += "<undef />";
            }

            response_str += "<key>experiences</key>";

            if (allowed.Length > 0)
            {
                response_str += "<array>";

                foreach (UUID id in allowed)
                    response_str += string.Format("<uuid>{0}</uuid>", id);

                response_str += "</array>";
            }
            else
            {
                response_str += "<undef />";
            }

            response_str += "</map></llsd>";

            return Encoding.UTF8.GetBytes(response_str);
        }
    }

    #endregion

    public class ReadBaseStreamHandler : BaseStreamHandler
    {
        public ReadBaseStreamHandler(string method, string url) : base(method, url, null, null)
        {
        }

        protected static byte[] ReadFully(Stream stream)
        {
            byte[] buffer = new byte[1024];
            using (MemoryStream ms = new MemoryStream(1024 * 256))
            {
                while (true)
                {
                    int read = stream.Read(buffer, 0, buffer.Length);

                    if (read <= 0)
                    {
                        return ms.ToArray();
                    }

                    ms.Write(buffer, 0, read);
                }
            }
        }
    }
}

