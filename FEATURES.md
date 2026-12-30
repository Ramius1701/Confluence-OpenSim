# Features

What Confluence-OpenSim actually has, organized by area. For how any of
this was built, tested, or debugged, see `PROJECT_LOG.md`. For what's
planned or still missing, see `ROADMAP.md`.

- [Web & Admin UI](#web--admin-ui)
- [Native Economy, Search & Grid Services](#native-economy-search--grid-services)
- [Moderation & Access Control](#moderation--access-control)
- [Display Names & Identity](#display-names--identity)
- [Scripting: LSL and OSSL](#scripting-lsl-and-ossl)
- [World and Environment](#world-and-environment)
- [Database](#database)
- [Control-Plane Security Hardening](#control-plane-security-hardening)
- [Included Add-on Modules](#included-add-on-modules)
- [MoneyServer](#moneyserver)

## Web & Admin UI

A native, Robust-hosted grid portal — not an addon-module, and not a
replacement for `OpenSim-Grid-Interface`, a separate, independently
maintained PHP project that plays the same role this repo's
`addon-modules` do: an optional alternative to the built-in Web UI for
grid owners who'd rather not run it. That project isn't distributed
with or part of this repository; see README.md's attribution section
for how its page structure informed this UI's design. Login is unchanged
since day one — avatar name + in-world password — but the first
avatar a resident registers or logs in with now becomes a master
account behind the scenes, auto-linked the moment it has a real
email, that can own and switch between multiple avatars. No separate
portal credential — one login, one password, same as always. One
email per master account, enforced the same way SL enforces it at
signup — a duplicate email is rejected outright, never silently
merged on a text match, so no one can gain visibility into another
resident's account just by knowing their email. A
resident-facing suggestion box, reviewed from the admin console, sits
alongside the existing support-ticket system.

### Public pages

- Grid status feed for viewers (2026-11-08): `/gridstatus/feed` is an Atom feed of what changed on the grid - Robust
  starting, a public region going offline or coming back, grid services failing or recovering - plus the latest news
  posts. Point `[GridInfoService] GridStatusRSS` at it (and `GridStatus` at `/gridstatus`) and viewers show it in
  their Grid Status window; Aurora also flashes its toolbar button on a new entry. An outage is one entry in Second
  Life's status-page form: "Investigating" when it starts, "Resolved" added when it ends (Aurora shows it as ongoing,
  then over). A change is reported once two checks a minute apart agree, so one slow answer is not an outage. Hidden regions never appear. The history is kept
  in memory for seven days and starts again when Robust restarts.
- Home page written for two readers: somebody who has never tried a
  virtual world and somebody coming from Second Life. A photo with a
  headline and sign-up button, live "Open now" figures, the
  free-first-region offer (see Store below), places to go (the photos
  enabled in the Homepage Gallery, plus up to 5 busy regions —
  admin-togglable, since live avatar locations are a privacy
  tradeoff), three steps to get in, testimonials, news, events,
  classifieds and the Hypergrid address. Headline and introduction are
  edited in Grid Settings > Home Page.
  Testimonials are self-service at `/testimonial` and admin-approved;
  an edit returns a quote to unpublished. The staff list ("Grid Team")
  is on the About page. All of it is empty or neutral until a grid
  owner fills it in; no specific identity is baked in.
- "What brings you here?" (`/start`): a page each for somebody new to
  virtual worlds, somebody leaving Second Life (what OpenSim is, what
  stays the same, what can't come along) and somebody who already uses
  OpenSim (Hypergrid address, region sizes and prices from the store,
  what runs here, backups). What a grid charges or promises is added by
  its owner as "Title | text" lines in Grid Settings > Home Page.
- Place pages: `/region` shows a region's photo, description, teleport
  button, who is there and its parcels. The Homepage Gallery sets which
  region a photo shows; without one the world map picture is used.
  Destinations uses the same pictures, open places first.
- Public News (`/news`) and Events (`/events`) pages; event times are
  shown in the reader's own time zone.
- Get a Viewer adds the grid to Firestorm with one click (its
  `gridmanager/addgrid` command), with the steps by hand beside it. Help
  starts with "Your first ten minutes", and the dashboard shows a new
  resident what to do next until their first visit in-world.
- Pages carry a description and picture for search engines and shared
  links.
- "What you can do from your viewer" on Help and Features: reporting,
  blocking, search, groups, profile, display name, land and uploads, with
  Firestorm's menu names.
- Banned and deleted accounts (negative user level) are not listed in
  people search, on the website or in the viewer, or on the Economy page.
  Admin pages show them.
- The Economy page shows grid totals to everybody and a resident their own
  balance. Names, balances and payments of others are for admins only.
- Free first region (Grid Settings > Economy): only after the trial
  period (`NewAccountThresholdDays`), only for somebody who has been
  in-world in the last 7 days, and one per person across all
  avatars linked to the same web account. Trial Members can buy a region
  at the normal price, which does not use up the free one; the site says so.
- One look on every page: the same header photo, colors and buttons on
  public pages, resident and admin pages, and the viewer's login screen.
  Drop `hero.jpg` (about 2000 pixels wide) next to `logo.*` in the
  `WebBranding` folder beside Robust; without one a plain gradient is
  shown.
- Self-service sign-up. New residents get the grid's first
  `DefaultRegion` as their home, normally its welcome area, so flag
  only that one. There is an optional avatar-
  selection starter-look carousel — admin-curated "model" accounts
  (dressed up in-world like any normal avatar, no separate archive
  format) a new resident can pick from to start already looking like
  something, cloning that model's shape/skin/clothing/attachments onto
  the new account via the same appearance-copy mechanism RemoteAdmin's
  `admin_create_user` already used. Shows nothing until an admin adds
  at least one look.
- Grid-wide search (People/Places/Events/Classifieds/Groups, plus a
  dedicated Land for Sale page with size buckets, per-region maturity
  filtering, and trending/autocomplete).
- Signed in automatically inside the viewer, as in Second Life: the
  viewer's search Web tab and profile pages open the portal already
  signed in as the avatar that is logged in, for as long as that login
  lasts (login sends a sign-in URL and token; needs https and
  `[LoginService]` OpenIDServerURL plus ProfileServerURL).
- An interactive Leaflet world map — region search, live "Show Users"
  online-resident markers, popups with owner name/size/Hypergrid
  status, drawing only regions actually online right now, with an
  all-regions table below covering the full roster and its own status
  column.
- A per-region profile page — thumbnail, owner, maturity rating, live
  online status, and a one-click teleport/hop link, linked from the
  world map and search results.
- A viewer download page.
- A live grid-capability "Features" page.
- Support tickets, for residents and guests. Tickets are numbered (#1,
  #2, ...) and each one keeps its whole conversation. Staff reply from the
  admin queue; the resident gets an in-world notice and a copy in their
  website Messages inbox, both from "Support" and both pointing to the
  ticket page, where they answer. Neither can be answered by IM, so
  support stays in the ticket system. A resident who is in-world at the
  time also gets a blue notification box that stays in the viewer's
  notification list until dismissed. Guests get the reply by email when
  SMTP is set up.
- Admin-rights audit lines in each region log: `[GOD MODE]` when someone
  switches god mode on or off (or is refused it, or arrives with it on),
  and `[OBJECT ACCESS]` whenever someone takes, copies, deletes, returns,
  duplicates, re-owns, changes the permissions of, copies the contents out
  of, buys (with the price), or opens a script or notecard inside an object
  they do not own, with the owner, creator, region and
  position, and "(god rights)" when the actor has admin rights. Grid gods
  (`allow_grid_gods`, user level 200+) have rights over every object
  whether or not god mode is switched on, so this is how their use shows.
- Admin-managed static pages (About/ToS/DMCA) and news/events feeds.

### Resident self-service

- Dashboard — stat cards, a "you have new activity" banner surfacing
  unread mail/waiting offline messages/open tickets in one place, a
  Recent Activity audit log for the linked account, quick links.
- Public profile — the resident's own full group-membership list is
  always visible to themselves regardless of each group's "show on
  public profile" flag (which only ever gates what *other people*
  see), plus regions-owned, both privacy-aware.
- Friends list, split into This Grid / Hypergrid, each showing what
  rights you've granted them.
- A full partner proposal flow (propose/accept/decline/cancel/breakup),
  reachable from the web dashboard AND in-world via OSSL functions any
  scripted object can call (see "Scripting: LSL and OSSL" below) - the
  same backend either way, no separate state to keep in sync. Every
  transition (propose/cancel/accept/decline/breakup) sends the other
  party a real offline message - readable at `/offline-messages` and
  surfacing in the dashboard's unread-activity banner - so nobody finds
  out about a proposal or a breakup only by happening to notice their
  own profile changed.
- Transaction history, classifieds/events management.
- My Regions — estate-owner region management (OAR backup that shows when it is finished or failed, restart,
  full estate settings/access-list editing) for any resident who owns
  one, not just admins, in a compact per-region table. Includes a
  self-service currency-module picker: an owner can switch their own
  region to ConfluenceCurrency directly, but selecting Gloebit only
  files a support ticket for an admin to complete (it also touches a
  grid-wide, real-money-affecting allowlist, not just that region's
  own config).
- Search (`/search`, also the viewer's Search window) — tabs with counts, best match first, sorting, pages, maturity
  rating, teleport and map links, spelling help; browse places, events, classifieds and land without typing. Admins can
  clear trending searches; residents' names are never saved in them.
- Destination guide (`/guide`, the viewer's Destinations window) — popular, featured by kind, events, all places.
- My Land — per-parcel search / Destination Guide visibility toggles.
- Inventory backup (IAR).
- Account changes (password/email), self-service account deletion.
- Self-service recovery codes — 5 one-time backup codes to reset your
  own password without needing a working email.
- Offline messages are a real persistent inbox — visiting the page no
  longer silently deletes them, per-message delete alongside Clear All.
- Create a brand-new avatar (email-verified, so an unclaimed request
  can't squat a name), import an existing avatar by proving its
  in-world password once (never stored) — including absorbing that
  avatar's own solo account into yours if it already has one,
  self-service, no support ticket needed — and switch between every
  avatar linked to the account. Backup (save) only, by design — see
  `ROADMAP.md`.

### Admin console

- `/admin` landing page — an at-a-glance KPI row (Grid Health, Open
  Abuse Reports, Pending Tickets, New Accounts, and Pending
  Testimonials when any exist) instead of a bare grid of links, so a
  busy admin can see whether anything needs attention without opening
  every sub-page in turn. Every figure reuses a call another handler
  already makes, not new plumbing.
- User management — search, create, edit; ban with optional
  auto-expiry; soft-delete (reversible lockout — scrambles the
  password and marks the account Deleted, recoverable by un-banning
  plus a fresh password reset) or a separate permanent Remove (deletes
  the account, credentials, home/last location, friendships, inventory
  structure, appearance, and currency history outright — refuses if
  the resident is online or owns an estate; anything they ever
  uploaded stays in the asset store untouched either way); kick/message
  an online resident; admin-set password reset; login-as-user for
  support.
- Estate management — create estates, edit settings, manage
  managers/access/ban/group lists, and move a region to another estate
  (admin only; the region restarts to use it), so only some of an
  estate's regions can be made members-only.
- Grid-wide group oversight — list every group, moderate
  visibility/enrollment flags, delete a group.
- Abuse report review — a real editable queue, not read-only:
  `Active`/`AssignedTo`/`Notes` fields track resolution and ownership
  per report, financial/transaction reporting, grid statistics.
- Static page and news/events content management.
- `/admin/starter-looks` — CRUD for the `/register` starter-look
  carousel: pick which existing account is the model by name, set
  display order, enable/disable a tile.
- Grid Settings > Homepage Gallery, Testimonials, and Grid Team — the
  admin side of the identity features above: caption/order/
  enable already-dropped showcase photos; approve, order, or reject
  resident-submitted testimonials; add staff by account name with a
  role and optional bio.
- `/admin/audit-log` — a real, structured admin accountability trail,
  separate from residents' own activity history: who did what, to
  what, and what changed, for bans/unbans, user level changes,
  account soft-delete/removal, grid name changes, and the grid-wide
  login toggle. Read-only and append-only by design (no edit, no
  delete on any row) — an audit log that can be rewritten isn't one.
- Grid settings, including a grid-wide login toggle (blocks new
  logins server-side at `LLLoginService`, with a configurable closed-
  message shown to anyone who tries) and an opt-in "clear all map
  tiles on next restart" toggle for the rare case tiles have gone
  stale (off by default, since tiles only ever refresh when a region
  re-uploads one).
- A web-based region console, per-region Hypergrid open/close
  toggling, on-demand map-tile regeneration, and a currency-module
  picker with full power: an admin can switch any region directly to
  either ConfluenceCurrency or Gloebit, and choosing Gloebit also adds
  that region to `Gloebit.ini`'s grid-wide `GLBEnabledOnlyInRegions`
  allowlist automatically (setting a region's own `.ini` alone isn't
  enough for Gloebit to actually activate).
- A region config file browser/editor — every region's raw `.ini`,
  discovered automatically (no filesystem/RDP access needed), with a
  restart button for changes that need one to take effect.
- A Simulators page listing every discovered region process with live
  Running/Stopped status and per-row Start, graceful Stop (with a
  pre-flight check that refuses if the region is mid-backup, so a
  shutdown can never land on top of one in progress), and permanent
  Remove actions — plus Start All/Stop All for everything at once, and
  a Restart All that's a real rolling restart: every currently-running
  region gets the same 120-second in-world countdown warning a single
  region's own Restart button sends. Regions flagged DefaultRegion/
  DefaultHGRegion (a grid's own landing/hub simulators, set durably via
  `Region_<Name> = "DefaultRegion"` in Robust's own `[GridService]`
  config - not a one-off DB edit, which gets silently recomputed away
  the next time that region itself restarts) restart first, one at a
  time - each one's full warn-then-stop-then-start cycle finishes, and
  it's confirmed genuinely ready again (the same login-enabled check
  the status pill above uses), before the next hub region or the rest
  of the grid begins. Only once every hub region is a real, live
  refuge does the remaining rolling sequence start, staggered 30
  seconds apart, so the whole grid is never dark at the same moment.
  This two-phase design exists because the more obvious version -
  firing every hub region on its own thread and polling "is it back up
  yet" - looked right but wasn't: a region's own port stays alive and
  answering through its entire warning countdown right up until the
  real stop, so that poll saw the still-running OLD process as already
  "up" and let the rest of the grid start within seconds, live-verified
  more than once against real hub regions before landing on strictly
  sequential, no-polling handoffs instead. The 120-second countdown
  itself is now unconditional, too - vanilla OpenSim's own restart
  code used to skip straight to an instant, unwarned restart whenever
  a region happened to be empty at the moment the command fired,
  which made every one of the timing fixes above unreliable in
  practice (the same "region restart 120" call could take ~0 seconds
  or the full ~125+ depending purely on who happened to be online),
  and meant a region with someone in it could still restart with zero
  warning if it emptied out between the click and the countdown.
  Removed by design: every restart always warns and counts down the
  same way regardless of occupancy, matching how a real SL simulator
  restart behaves. Every Start/Restart
  also re-syncs that region's own `bin\` from the grid's shared master
  folder first (see README.md's "Updating a grid-mode deployment") -
  this is how a grid owner rolls out a new Confluence build too, not
  just a special case for provisioning: overwrite the master folder,
  then Restart (or Restart All) to pick it up, no manual per-region
  file copying ever needed. All three bulk actions
  run in the background so they can't time out a reverse proxy sitting
  in front of the WebUI. Remove works the
  same way for any region, self-service Store order or originally
  static — it deletes the simulator's config folder and any
  grid-registration rows referencing it (never the region's actual
  content or any asset), and releases a Store order's held
  port/grid-location for reuse if there was one. Only Robust itself
  needs to be running for the WebUI to work — regions are separate
  processes.
- A settable Banker Avatar (Grid Settings) — an account fee/purchase
  transfers actually flow through instead of an untracked void, same
  concept as the classic MoneyServer's own BankerAvatar setting.

### Store

Residents spend in-world currency — ConfluenceCurrency or Gloebit,
their choice at checkout — on an admin-managed catalog of
prim-capacity packs and self-service region orders.

- Region orders are sold across four SL-style types — Full Region,
  Homestead, Openspace, Event. Full Region and Event come in four
  VarRegion footprints (1x1/2x2/3x3/4x4) with prim/agent capacity that
  scales with size; Homestead and Openspace are single-size, fixed-
  capacity entry tiers. Only Full Region can grow further after
  purchase via packs. Mainland is reserved for grid-owned
  infrastructure (Region B, Region G) and isn't sold through the
  Store's buyer-facing catalog.
- Prim packs (3 flat tiers) add to whatever the region's current cap
  already is — every region can have a different baseline — and apply
  instantly, persisting through the target region's own remote console
  (no restart needed). Max Agents packs work the same way but only for
  Full Region; Homestead/Openspace/Event capacity is fixed and can't
  be expanded.
- Region orders auto-generate the new region's `.ini`/port/grid
  location and launch it automatically on successful payment, no admin
  click needed, with an admin "Start Region" button in the Store
  Orders queue as a manual retry path for the rare case the automatic
  launch itself fails. At checkout, region orders also let the
  resident join one of their own existing estates instead of always
  creating a new one.
- Gloebit purchases run through this feature's own Robust-native
  OAuth2 integration — independent of the region-side Gloebit module,
  reusing the same merchant key so it's the same real account either
  way.
- A resident's first-ever region of one configurable type is free — a
  real acquisition incentive, checked against their actual order
  history rather than a separate entitlement flag, so it can't drift
  out of sync with what really happened. Which type (Homestead by
  default, or Openspace/Full Region/Event — or disabled entirely) and
  whether to advertise it as a home-page banner are both admin-set
  (Grid Settings → Economy), not hardcoded to any one grid's choice —
  Casperia runs Homestead, but another grid owner can point this at
  whichever SKU fits their own catalog, or turn it off. Any region
  after the first (or any other item) charges the catalog's normal
  price. Homestead is otherwise the one genuinely free, one-time
  purchase type; Openspace, Full Region, Event, Prim Packs, and Max
  Agents Packs all auto-renew every 30 days, charged automatically
  from the resident's chosen currency — if the free-first incentive is
  pointed at one of those instead, only the first billing period is
  waived, and it auto-renews at the regular price after that (the
  home-page banner's own wording reflects whichever is true). A missed
  charge gets a grace period, then real suspension — the region is
  stopped (never deleted) or the specific pack's capacity is clawed
  back — reinstated automatically the moment billing catches up.
  Admins can still manually extend/renew from the Store Orders queue
  regardless.
- Admins can provision any region — any type including Mainland, any
  size, any capacity — for any resident with no purchase at all, via
  a dedicated Create Region tool that bypasses the Store's catalog and
  payment steps entirely while reusing the exact same provisioning
  path a real purchase uses.

### Marketplace

A native, viewer-integrated DirectDelivery marketplace — SL's actual
`DirectDelivery` capability, traced from Firestorm source — browse and
buy from a web browser (`/marketplace`), ConfluenceCurrency checkout,
auto-merchant for every resident (no merchant-status gate), unlimited
or real finite stock per listing. Merchants manage their own listings
from `/marketplace/manage` (upload a snapshot, associate inventory)
since real SL viewers hard-block their own in-world Marketplace
Listings floater outside actual Second Life — buying and browsing stay
web-based, matching real SL's own split between the viewer floater
(listing management only) and marketplace.secondlife.com (the actual
storefront). See `MARKETPLACE.md` for setup/usage. Live-verified
end to end, including a real currency transfer and item delivery
between two independent accounts, with both sides' already-connected
sessions correctly notified in real time (no relog needed).

## Native Economy, Search & Grid Services

Backed by MySQL/PostgreSQL/SQLite, replacing what would otherwise be
external dependencies:

- **Currency Service** — in-world virtual currency only, not a
  real-world payment service. A native `IMoneyModule` implementation
  (`ConfluenceCurrencyModule`) usable as the default economy instead of
  Gloebit, MoneyServer, or a third-party service, sharing its ledger
  with the Web UI's transaction reporting. Handles object purchases
  (including automatic refund if delivery fails after payment) and
  scripted Pay-dialog price queries.
- **Search Service** — a working grid search built in as core
  functionality, not an optional external server most grids never
  stand up. Answers both the in-world Directory floater and the Web
  UI's search pages, including trending queries and autocomplete.
- **Events, News, Grid Settings, Static Page, and Support Ticket
  services** — the content and configuration backends the admin
  console manages.

## Voice Chat

In-world voice, region and parcel-aware, no per-grid-owner service
subscription required:

- **os-webrtc-janus** (`OpenSim/Addons/os-webrtc-janus`) — the in-tree
  WebRTC voice region/service module framework (`WebRtcVoice`/
  `WebRtcVoiceRegionModule`/`WebRtcVoiceServiceModule`), speaking the
  same client-side protocol Firestorm/AyaneStorm's built-in WebRTC
  voice already uses (no viewer plugin needed) via a pluggable
  `SpatialVoiceService`/`NonSpatialVoiceService` backend connector -
  its default target (Janus Gateway) needs a Linux host and can't be
  run or verified on this Windows grid. Since 2026-10-20 (Tranquillity
  #345) it reads Janus's 64-bit session and handle ids (they read as 0,
  so the service disabled itself on its first request), and one service
  serves both roles when both settings name the same DLL.
- **Parcel voice rules apply everywhere** (Tranquillity #350, 2026-10-20): a local voice request is
  checked against the parcel the avatar stands on, as Vivox/FreeSwitch do, not the parcel id the viewer
  sends. Stock viewers send no id on a parcel that uses the estate voice channel (the default), so a
  parcel's voice-off setting and ban list used to be skipped there; they now apply on every parcel and on
  TaxFree estates too. A neighbour region's (child agent's) request keeps the estate room unless it
  names a parcel near the avatar. Applies to ConfluenceVoice and Janus alike (the region module is shared).
- **Voice request hygiene** (Tranquillity #348, 2026-10-20): a refused voice request is replayed to the
  viewer's immediate retries for `[WebRtcVoice] RefusalCacheSeconds` (default 5) instead of re-running the
  checks twice a second, and a full room answers HTTP 409 (the viewer's "channel full"). For Janus: requests
  wait for their result at most `RequestTimeoutMs` (they waited without limit), a half-built session is
  destroyed, every join first asks the mixer to create its room (no stale room cache), a room number can no
  longer be the one value that crashed the calculation, empty rooms the service made are removed after a
  grace period, and `[JanusWebRtcVoice] PluginName` picks the mixer plugin (#347). The Janus API and admin
  secrets are kept out of log lines, a secret under 32 characters draws a startup warning, and
  `JanusGatewayCACertificateFile` trusts a private CA for an https gateway (#349).
- **ConfluenceVoice** — a purpose-built, Windows-native voice server
  filling that backend role, so the whole stack runs without Linux
  infrastructure. Its own separate project
  (`github.com/Ramius1701/ConfluenceVoice`, own git history, not part
  of this repo — same relationship OGI has to Confluence), carrying
  forward the spatial-mixing/Opus-encoding/SDP-handshake engine from
  the open-source `wolfvoice` project (full attribution retained per
  Apache-2.0), repackaged to run as an ordinary Windows console
  program reading a `confluencevoice.toml` instead of a Unix system
  service. Talks to `WebRtcVoiceServiceConnector`'s plain JSON-RPC
  client over HTTPS - no Janus/Linux dependency anywhere in the path.
- **Live status**: configured on all 15 of Casperia Prime's regions
  (`[WebRtcVoice] WebRtcVoiceServerURI` pointing at a running
  ConfluenceVoice instance), replacing the grid's previous Vivox-
  compatible service grid-wide - each region's ini keeps a
  `.pre-confluencevoice.bak` rollback copy from that migration.
  Two real gaps remain open, both left as deliberate choices rather
  than oversights: the HTTPS endpoint still uses a self-signed
  development certificate (a public deployment needs a CA-issued cert
  before viewers outside the LAN can trust it), and ConfluenceVoice
  runs as a plain console program with no Windows Service wrapper yet
  (so it doesn't start automatically with the host).

## Moderation & Access Control

- Temporary/timed account bans self-clear on expiry through both the
  real grid/viewer login and the web dashboard/admin login.
- Unbanning restores an account's actual prior level rather than
  resetting it.
- Deleting a group cleans up its membership, role, and role-membership
  rows, plus any resident's dangling active-group reference.
- Grid-wide viewer ban by IP range and client signature.
- **Program-controlled (AI) avatars** (opensim-master, 2026-12-19): an account can be marked as automated
  (`set user automated` on the Robust console) and given a human sponsor (`set user sponsor`); `llGetAgentInfo` reports
  it and NPCs as `AGENT_AUTOMATED`. An estate's "Must not be a scripted agent" keeps them out, asking a visiting
  avatar's home grid when needed, and people get a notice the first time they chat with one, as in Second Life.
- **Inventory and group notices answer only their owner** (Tranquillity v1.2, extended; 2026-12-25): the inventory
  service reads, moves and deletes items and folders only for the resident they belong to, and group notices go only to
  the group's members. A no-copy item that cannot be taken from its owner when it is given or rezzed is not duplicated,
  and a web login key works once even for two logins at the same moment.
- **Frozen avatars can be kept from chatting** (`[Chat] FrozenAvatarsCannotChat`, off by default; Tranquillity
  #529): with it on, an avatar frozen by a parcel or god freeze cannot use local chat. Off by default because
  `osAvatarFreeze` and a TeamCombat death also freeze an avatar. The remote console refuses sessions that do not
  exist (#528).
- Sim protection: opt-in FPS auto-mitigation under load, with
  auto-restart of a genuinely deadlocked region.
- On-demand/soft-start regions.
- A secured web-based region console channel, backing the admin UI's
  Kick/Message and free-form console features.
- A native mute-list service, answering the same viewer protocol real
  Second Life uses.
- `take_copy_restricted` — optional, off by default — blocks bystanders
  from taking a copy of someone else's rezzed full-permission object, by
  Take Copy or by Duplicate (shift-drag; covered since 2026-12-18). The
  owner, friends the owner lets modify their objects, and gods with god
  mode switched on are not affected; a grid god with god mode off is.
- `DenyNewAccounts` — optional per-estate protection against throwaway
  accounts, computed from account age against a configurable threshold.
- **Trial Member** account tier — public self-registration starts every
  new account as Trial Member, automatically promoted to Resident once
  past the age threshold. Trial Members are blocked from Adult-rated
  regions and Mature-flagged groups until promoted.
- **Account membership types** — Resident, Trial Member, Grid Team, and
  Supporter (the last two are Confluence additions beyond stock SL's
  set), shown as an in-world profile badge.

## Display Names & Identity

- Viewer-compatible Display Names for local users, including CAPS,
  storage, and account-service integration.
- Display names survive region restarts and cross-sim hops.
- Hypergrid Display Name lookup and federation.
- Single-name and `username` login handling.
- Terms-of-service acceptance during login.
- Stale Hypergrid identity self-repair: local login and outbound
  Hypergrid launches correct a stale (not just missing) home/gatekeeper
  URI against the canonical configured value — relevant for deployments
  on dynamic DNS. A `repair user service urls` admin console command
  covers accounts that haven't logged in since.

### Abuse Reports

Treated as core, not an optional add-on:

- Viewer Abuse Reports CAPS.
- Local and remote service connectors, Robust handlers.
- MySQL, PostgreSQL, and SQLite storage.
- Region-side submission support.
- Admin review queue in the Web UI, with real attached screenshots -
  the viewer uploads these as raw JPEG2000 (the same format every
  ordinary texture asset uses, confirmed against real Firestorm
  source), which the admin page now decodes and re-encodes as JPEG so
  it actually renders in a browser instead of a broken-image icon.
  Closed reports (marked not-open and saved) can be permanently
  deleted; an open report can't be, so evidence of something
  unresolved can't be removed by accident.

## Scripting: LSL and OSSL

### Parcel, terrain, inventory, and object control

- `osTriggerSoundAtPos`
- Parcel auto-return access via `PARCEL_DETAILS_OBJECT_RETURN` and
  `PARCEL_DETAILS_TELEPORT_ROUTING`
- `osReturnObjects` / `osReturnObject`
- In-world terrain console commands
- Script-controlled terrain textures and height ranges
- Sculpt-map animation (`llSetSculptAnim`)
- Hardware/IP/MAC banning, with PostgreSQL/SQLite parity

### Expanded LSL and OSSL compatibility

- `llSignRSA` / `llVerifyRSA` — RSA signing/verification over PEM keys.
- `llGetRegionTimeOfDay`, `llTransferOwnership`, `llSitOnLink`.
- Phlox `llTransferOwnership` asks the agent first, as in SL, and the object changes hands only when they accept;
  the checks run again at that point, one open offer per object (`TRANSFER_THROTTLE`), no offer to an agent who
  muted the object or its owner (Tranquillity v1.2 security fix, 2026-12-19).
- `llGetObjectDetails`' `OBJECT_LOCKED` and `OBJECT_VOLUME_DETECT` -
  `OBJECT_LOCKED` matches the real viewer's own Edit floater "Locked"
  checkbox exactly (the owner's current Move permission is cleared,
  not a separate dedicated flag); `OBJECT_VOLUME_DETECT` reads the
  same internal state `llVolumeDetect` already sets.
- `llSetLinkRenderMaterial`, `llSetLinkGLTFOverrides` — a full PBR
  material override pipeline. `PRIM_GLTF_BASE_COLOR` /`_NORMAL` /
  `_METALLIC_ROUGHNESS` / `_EMISSIVE` are wired into both
  `llSetPrimitiveParams`/`llSetLinkPrimitiveParamsFast` and
  `llGetPrimitiveParams`/`llGetLinkPrimitiveParams`. Real PBR terrain
  editing (`ModifyRegion` capability) is also implemented, alongside
  the pre-existing per-face material override support.
- `llReturnObjectsByOwner` and `llReturnObjectsByID` (2026-10-13), to SL's rules: needs
  `PERMISSION_RETURN_OBJECTS` granted by the script owner (or, for a group-owned object, a member of
  the group's Owners role); scopes `OBJECT_RETURN_PARCEL`, `OBJECT_RETURN_PARCEL_OWNER` and
  `OBJECT_RETURN_REGION` (estate owner/managers only); the parcel owner's, estate owner's and
  managers' objects, and objects owned by the land's group, are not returned; objects go to their
  owners' Lost and Found (never deleted), throttled to the region's prim capacity per hour; SL's
  `ERR_*` codes. The same rules as Phlox's.
- `llIsExperienceTrusted`, `llGetExperiencePermissions`,
  `llExperienceCanAutoGrant`, `llGetExperienceKeyValueStoreStats`.
- `osPerlinNoise2D`.
- `llGetEnv("grid")` — the grid's configured name, with no OSSL
  permission needed (previously only reachable via `osGetGridName()`).
- In-world partnering: `osProposePartnership`, `osRespondToPartnershipProposal`,
  `osCancelPartnershipProposal`, `osEndPartnership`, `osGetPartnerId` -
  lets a scripted object (a ring, a chapel altar, anything a resident
  builds) run a real propose/accept ceremony using each avatar's own
  touch, rather than object ownership, as consent - any resident can
  rez one and have it work for whichever two avatars actually click
  it. Ending a partnership only ever needs the one caller, so it also
  works when a partner is offline, on another region, or gone for
  good. Same backend state as the web dashboard's own `/partner` page -
  either path reflects instantly in the other. Threat level Moderate
  (propose/respond) and Low (cancel/end/get), so like every other OSSL
  capability here it's disabled for ordinary residents by default until
  a grid operator widens `Allow_osProposePartnership` etc. on whichever
  regions should host this kind of content.

### Combat2 scripting

- `llDamage`, `llAdjustDamage`, `llDetectedDamage`, `llDetectedRezzer`.
- Persisted object-health support.
- `on_damage`, `final_damage`, `on_death` events, with a transaction
  window so `on_damage` can override the amount before the other two
  events fire. Real YEngine events since 2026-10-13: `on_damage(integer
  num_detected)`, `final_damage(integer num_detected)`, `on_death()`
  (before that YEngine had no event codes for them, so a script
  declaring one could not compile and the posted events were dropped).
  Damage to an avatar - collisions, `llDamage` from either script
  engine, and YEngine's `osCauseDamage` / `osCauseHealing` (healing as
  negative damage, since 2026-10-14) - goes through one core path, so the scripts in the avatar's
  attachments get these events whichever engine runs them, and
  `llAdjustDamage` in `on_damage` changes what lands. Damage to objects
  (object health) stays YEngine's own.
- SL's prim rules `PRIM_SIT_FLAGS`, `PRIM_DAMAGE` (damage and damage
  type) and `PRIM_HEALTH` in `llSetPrimitiveParams` /
  `llGetPrimitiveParams`; `llGetObjectDetails`' `OBJECT_HEALTH`,
  `OBJECT_DAMAGE`, `OBJECT_DAMAGE_TYPE` (objects and avatars);
  `REZ_DAMAGE` and `REZ_DAMAGE_TYPE` in `llRezObjectWithParams` now
  reach the rezzed object; and the `DAMAGE_TYPE_*` constants
  (`DAMAGE_TYPE_IMPACT` to `DAMAGE_TYPE_EMOTIONAL`). Object damage type
  and health are kept on the object and saved with it (2026-10-13).

### EEP environment scripting

- `llGetEnvironment`, `llSetEnvironment`, `llReplaceEnvironment` —
  region- and parcel-level, gated by standard estate/parcel
  permissions.
- `llSetAgentEnvironment`, `llReplaceAgentEnvironment` — per-agent,
  gated by Confluence's Experience Tools permission system.
- Region and parcel sky/water access.

### Pathfinding

`llCreateCharacter`, `llUpdateCharacter`, `llDeleteCharacter`,
`llExecCharacterCmd`, `llNavigateTo`, `llWanderWithin`,
`llPatrolPoints`, `llPursue`, `llEvade`, `llFleeFrom`,
`llGetStaticPath`, `llGetClosestNavPoint`, backed by a self-contained
region-local A* engine (baked navmesh, obstacle avoidance, and
path-following that reuses the existing keyframe-motion system).

### Experience Tools

A real, backend-persisted system — not full Second Life Experience
service, and not the smaller "Experience-Lite" design some sibling
forks use:

- Self-service Experience creation from the viewer, with a configurable
  one-time creation fee and per-resident cap. The full CAP surface the
  viewer's native Experience profile/search/creation UI expects is
  implemented, not just the LSL functions.
- A real, backend-persisted key-value store (`llCreateKeyValue` and
  friends), not an in-memory dictionary.
- Permission grants and trust checks
  (`llRequestExperiencePermissions`/`llAgentInExperience`/
  `llGetExperienceDetails`/`llGetExperienceErrorMessage`). Grant once,
  applies everywhere: an avatar who trusts an Experience on one object
  is silently auto-granted on every other object sharing that
  Experience — no repeated per-object prompts, whether a script calls
  `llRequestExperiencePermissions` directly or the generic
  `llRequestPermissions`.
- A script's compiled-in Experience link survives region restart, OAR
  load, take-and-rez, and region crossing — persisted as a real
  database column and object-XML field, not just held in memory
  (previously only YEngine's own saved-script-state happened to paper
  over the gap on a simple relog; nothing restored it otherwise).
  Copying a script prim-to-prim keeps its Experience link too.

### Bot/NPC framework

A management framework for scripted bots, reachable from LSL/OSSL via a
58-function `bot*` set covering lifecycle, movement/navigation, chat/
IM/interaction/animation, tagging, persistence, profile/outfits, and
bot-hosted sensors/comms. Avatar-follow and tag-group management are
also available via `osNpc`.

Movement and events behave as InWorldz/Halcyon's did (ported from Tranquillity, 2026-10-11):

- **`bot_update(string botID, integer flag, list params)` is a real YEngine event**: a script can
  declare it and receive it. It reaches every script registered with
  `botRegisterForNavigationEvents` (and the script that created the bot), not just the last one:
  `BOT_MOVE_COMPLETE`, `BOT_MOVE_UPDATE` each time the bot moves on to a node, `BOT_MOVE_FAILED`
  on a timed-out move, and `BOT_MOVE_AVATAR_LOST` when a followed avatar leaves or goes past
  `BOT_LOST_AVATAR_DISTANCE`. SL-style scripts get the matching `path_update` too.
- **Navigation**: `BOT_TRAVELMODE_WAIT` points hold the bot for their seconds; a point not reached
  within `BOT_MOVEMENT_TELEPORT_AFTER` (60 s) is teleported to and the path goes on;
  `BOT_MOVEMENT_FLAG_FOLLOW_INDEFINITELY` loops the path.
- **`botFollowAvatar`** keeps following, with Halcyon's stop/start distances, running, flying,
  jumping and line-of-sight options. **`botWanderWithin`** raises `bot_update` and honours
  `BOT_WANDER_TIME_BETWEEN_NODES` / `BOT_WANDER_MOVEMENT_TYPE`.
- **`botMessageLinked`** delivers a `link_message` to the scripts in the bot's attachments.
- **Persistent bots** come back after a region restart under the key they had.

### Sit targets and avatar animation

- Enforcement of scripted-only sit targets.
- Storage and lookup for LSL sit flags.
- A sit target made active at a zero offset (`[PRIM_SIT_TARGET, TRUE, ZERO_VECTOR, ...]`; `llSitTarget` with a zero offset removes one, as in SL) is kept
  through region crossings, take and rez, and OARs (2026-10-13).
- Configurable male and female walk-animation overrides.
- Movement-animation resend protection.

### Region crossing and attachment reliability

- Configurable transfer and cleanup timeouts.
- Preservation of crossing velocity.
- Reduced attachment detach/reattach flashing.
- Duplicate and failed attachment cleanup, with a phantom-attachment
  reconciliation fix for the case where an avatar is already at its
  attachment limit on arrival.
- Coordinated queued attachment-script restarts, including on the first
  Hypergrid jump to a foreign grid — attachment scripts wait for the
  real (asynchronous, sometimes slow) asset fetch to finish instead of
  starting on a fixed timer, so a HUD or AO doesn't go permanently dead
  because its assets hadn't arrived yet.
- Widened, adaptive region-crossing prediction window, plus a
  pre-warmed access-check cache that lets a normal crossing skip a
  network round-trip on a cache hit.
- Physics no longer freezes a crossing vehicle/prim before a valid
  destination region is confirmed, shrinking the freeze window and
  removing the old "stuck at the border on a failed crossing" case.
- The saved vehicle record keeps what a script set through a rez, copy,
  region restart or crossing: per-axis motor timescales, motor decays
  above 120 s (each engine applies its own limit), and InWorldz's vehicle
  types, parameters and wind efficiency vectors (Tranquillity #295/#314;
  in-world check TESTING 2.7). The record can also carry the motors'
  running state across a border for an engine that supplies it.
- Wind: the ZephyrWind plugin (Tranquillity #315/#321/#322, from Halcyon) -
  terrain-shaped surface wind, wind aloft and underwater currents on 16 m
  cells, `[Wind] wind_plugin = ZephyrWind`; Phlox `iwSetWind`; `llWind` reads
  the wind at the object's height; non-finite wind values refused. Script wind
  volumes (#320, `[WindVolumes]`, off by default): since 2026-10-22's #372 their
  wind is part of the wind the region reports at a point (llWind's horizontal
  part, iwWind all three), a volume ends when the object that made it leaves,
  and the console lists and clears them ("wind volumes", "wind volumes clear").
  A `wind_update_rate` below 1 falls back to the default (#371).
- Physical objects drag and turn as on Second Life (Tranquillity #283,
  #288, #297): a mouse drag steers the object with its move-to-target, so
  it can be lifted and stops at the cursor, and a Ctrl-Shift turn steers it
  to the rotation shown with the look-at controller; scripts' own targets
  come back after the release. Attachments' llSetBuoyancy /
  llSetHoverHeight / llStopHover act on the wearer and end on detach
  (#282); a part unlinked from a moving linkset keeps its motion (#291).
- **Per-network viewer addresses** (Tranquillity #302/#327, off unless configured): `[ViewerAddress]
  Addresses` (OpenSim.ini and Robust.ini, per region in Regions.ini) is an ordered list of
  `CIDR=address` / `CIDR` entries saying which region address each network of viewers is given at login,
  teleports, crossings and neighbour announcements - for a grid whose host resolves its own public name to
  a private address, where outside viewers could not cross borders. `LocalAddress` registers this
  machine's LAN address with the grid (nullable `regions.viewerLocalAddress`: MySQL 12, PostgreSQL 10,
  SQLite 2); `DnsServers` looks host names up through named DNS servers instead of the hosts file;
  hypergrid destinations always keep their own address. A crossing a neighbour refused is not retried for
  that avatar for 60 s, and `[Startup] ChildPresenceWaitSeconds` (default 30) sets the wait. Viewers are
  classified by the address the HTTP layer resolved (`[Network] XFFTrustedProxies`).
- Hypergrid teleports retry once on a pure transport failure (no reply
  reached the source at all) instead of failing outright on any single
  transient blip.
- After a Hypergrid teleport the avatar's child agents in the regions
  around the old one are closed (opensim #63); the jump was treated as
  local transit and they were left behind.
- The grid's public address for Hypergrid client verification (Tranquillity
  #301/#319) is looked up again every `[UserAgentService]
  ExternalIPRefreshMinutes` (default 30), so a dynamic DNS change heals
  without restarting Robust, and `[UserAgentService] PublicAddress` names
  it when the host resolves its own gatekeeper name to a LAN address. A
  failed lookup warns instead of stopping Robust. `[UserAgentService]
  DnsServers` (Tranquillity #387) asks named DNS servers for that name
  first, so a hosts-file LAN entry and dynamic DNS can live together; Robust
  warns at start when the address it settles on is private.
- Avatar baking/"cloud avatar" recovery is active on Hypergrid arrivals
  as well as local logins (previously local-only).
- A teleport (landmark, map click, or scripted `llTeleportAgent`)
  targeting a point inside a varregion larger than 256 units — real
  regions on this grid, not a hypothetical — now correctly resolves to
  that region regardless of which part of its footprint the target
  falls in, instead of only its first 256x256 cell.
- The viewer's inventory "Restore to Last Position" action works: an
  object taken (or returned to Lost And Found) can be rezzed back at
  its exact last in-world position and rotation, rather than the usual
  near-avatar placement a normal rez uses.

### Phlox script engine (optional, off by default)

A second script engine beside YEngine (2026-10-12). Its lineage is kept: InWorldz (the original engine) →
Halcyon → Legion Grid → Tranquillity → Confluence. LSL, OSSL (259 `os*`) and SLua (`//InWorldz.Phlox:slua`, a
Luau-flavoured language) compile to bytecode on a VM whose running state is saved, so a script resumes mid-event
after a region restart. Since 2026-10-14 it also has every function YEngine has here (Confluence's partnership,
avatar freeze and fly/walk flags, viewer name, link inventory giving, NPC tags/follow/say-to/look-at, the
environment and return functions, and `llCastRayV3`, the Experience trust queries, `llSetSculptAnim`), so a
script behaves the same on either engine. A grid owner turns it on with `[InWorldz.Phlox] Enabled = true`; a script then runs on
the engine its first line names (`//YEngine:` or `//InWorldz.Phlox:`, OpenSim's engine header since the 2008
XEngine/DotNetEngine days), else on the engine that already holds saved state for it, else on
`[Startup] DefaultScriptEngine`, which stays YEngine (Tranquillity #304, 2026-10-21). So a region can make Phlox its
default without resetting anything: running scripts stay on YEngine with their state, and only new or edited scripts go
to Phlox. `[InWorldz.Phlox] ScriptEnginesPath` moves Phlox's state and bytecode cache out of the binary tree. Since 2026-10-21 `llSetEnvironment` (every sky, water and day rule, region or parcel) and
`llSetAgentEnvironment` run the same rule parsers as YEngine (`EnvironmentRules`), where Phlox had day length and offset
only and a stub. Built with the solution; its test suite runs 5,561 tests (2026-10-16), and its SLua
conformance runner gives 60 pass / 0 divergent / 3 gaps. Linden Lab's own 49 LSL conformance scripts
(secondlife/slua `tests/conformance`, MIT) run on both engines in `LindenLslConformanceTests`; where an engine still
differs from Second Life, the test's `KnownDifferences` list names it and how many checks it misses (2026-12-17: 19
scripts on Phlox, 9 on YEngine), and each fix lowers that list. Port notes, the core hooks it needs and test details:
`OpenSim/Region/ScriptEngine/Phlox.ScriptEngine/CONFLUENCE.md`; setup: `doc/PhloxSetup.md`.

## World and Environment

### Region info

The Region/Estate floater's "Version:" field (and the console's `show
version`) reads `Confluence (Build N)` rather than an internal numeric
version/flavour string - matching how Second Life itself reports a
simulator's channel and build to residents/estate managers. Since each
region runs its own independent binary copy, this is always that
specific simulator's own real build number, not a grid-wide constant -
directly useful for spotting which regions have and haven't picked up
a rolling update yet. Live-verified with a real build mismatch: after
restarting one region onto a newer build than the rest of the grid,
crossing back into an older-build region correctly showed the
resident's viewer's own "different simulator version" notice.

Off by default (`[ClientStack.LindenUDP] ViewerSimulatorVersionOverride`
commented out in `OpenSimDefaults.ini`) so this real per-region number
actually reaches residents. A grid owner can set it to a fixed string
instead if they'd rather have quiet region crossings than build-number
visibility - some viewers pop a "different simulator version" notice
on every crossing where two regions' version strings differ, which a
grid running mixed builds mid-rolling-restart hits by design.

### Map tiles

Background, non-blocking rendering with exact geometry (mesh/sculpt,
alpha texture cards, water depth shading) rather than placeholder
boxes. Each 256m cell of a larger region gets its own tile, matching
how the map protocol actually addresses tiles.

Background maptile (re)generation defers while real avatars are
present so it doesn't compete for resources, but correctly ignores
NPCs when deciding that - a region with only bots/NPCs and no actual
residents still generates and uploads its tile normally instead of
waiting indefinitely for NPCs to "leave."

### Weather

`OpenSimWeather` (rain, snow, storms, lightning, thunder, wind, clouds)
with persistent precipitation, correctly-positioned lightning, and four
tuned weather profiles. Still reasonably described as experimental —
not scientifically simulated weather.

- **Each region's owner decides** (2026-10-16): weather is off in a region until its owner turns it on under
  My Regions > Weather, where they also choose whether it changes by itself and how long each weather lasts
  (default 1 hour). The region picks the change up within about a minute, no restart. A grid without the web portal
  uses the `[Weather]` ini as before.
- **The weather sky is per avatar** (2026-10-16): storms darken the sky and change the clouds for the people in the
  region, built from the region's own day cycle so the sun keeps moving, and the region's environment is never
  changed - a restart or crash can't leave a storm sky behind (it used to, until someone typed `weather clear`).
  Sunny gives the normal sky back (it used to keep the storm's). Parcels with their own environment, and avatars
  given one by a script, are left alone.
- **Aurora Viewer weather codes: removed in 0.7.1** (2026-11-22). 0.7.0 (11-17) marked each weather sky with what
  Aurora Viewer should draw; Aurora then removed region weather (its #4280) and the Confluence viewer followed, so the
  codes were taken out again.
- A region-wide `"WEATHER|<Kind>"` broadcast on a configurable channel
  lets independent scripted objects (fireplaces, seasonal clothing,
  umbrellas) react to weather without being part of the module.
- Optional pressure-driven auto-cycle pacing — weather can build and
  ease via a simulated barometric trend instead of a flat random pick
  on a fixed timer.
- Rain/storm/snow/blizzard particle density and lightning bolt length
  both scale correctly off the current `EmitterHeight` - a live tester
  found rain barely visible and lightning floating well above the
  ground without reaching it, both left over from tuning done before
  `EmitterHeight`'s default was raised to a sim-wide ~80m; density
  raised 4x and the bolt's length now scales with `EmitterHeight`
  itself instead of a fixed 26-46m range.

### Physics

Four selectable physics engines, chosen per-region via `[Startup]
physics` in that region's `OpenSim.ini` — a real choice, not a
hardcoded default:

- **ubODE** (default) — buoyant floating-prim water physics, boat wave
  response, rubber bounce and material density tuning, rolling
  resistance, avatar/object contact smoothing, and friendly avatar
  social physics. Mesh-decode failures notify the object's owner
  in-world instead of silently falling back to an invisible-wall
  bounding box.
- **BulletSim** — the other long-standing OpenSim physics engine, not
  a stock unmodified copy: shares some of the same absorbed water/
  wave-response tuning ubODE has above (see `PROJECT_LOG.md`).
- **PhysX** (`physics = PhysX`, experimental) - NVIDIA PhysX 5 through MagicPhysX, by Fred Beckhusen
  (DreamGrid), in opensim-master since 2026-12-06 and kept current from
  [Outworldz/Opensimulator_Physx](https://github.com/Outworldz/Opensimulator_Physx) (BSD-3). Sea waves the
  physics and the DreamStorm viewer share (`PhysXWaves`: Gerstner waves with `WaveSteepness` and `WaveCount`,
  changed live with the `physx_set_waves` XML-RPC),
  boat wakes and splash ripples (`PhysXWake`), and joints for rope bridges and chains (`physxJoin`,
  `physxAnchor`, `physxChain` and the rest, through `modInvoke`-style module functions: YEngine only for now;
  joint pieces flutter in GustyWind).
  The get-the-wave-viewer message is off unless `WaveViewerWarning = true`. See the module's README.md.
- **Jolt** (`physics = Jolt`, with `meshing = Meshmerizer`) - the
  [Jolt Physics](https://github.com/jrouwe/JoltPhysics) engine (v5.7.0 since
  2026-11-30, MIT, used in shipped commercial titles) through the `JoltPhysicsSharp`
  2.26 binding, with Legion's OpenSim module from his Tranquillity work
  (backend, vehicles, character controller) adopted 2026-10-12 and made
  Confluence-compatible: Mono.Addins registration, late-arriving mesh and
  sculpt assets rebuilt instead of left as boxes, flying avatars not held
  to the floor, and fixes for the Jolt 5.6 API (reversed avatar contact
  normals, a teardown heap corruption). Synced 2026-10-21 to Tranquillity
  develop `7c74cb6bed`, where Legion's series was merged (#329, #334,
  #338-#344: Halcyon vehicle motors and the InWorldz vehicle behaviour,
  prim hulls, a complexity limit, move-to / hover / look-at kept across a
  crossing, the `jolt` test commands in their own assembly) with its
  `[Jolt]` defaults and #325's mesher shape data. Built with the solution;
  its tests (8 projects) pass: 5,627, with 5 skipped. Off by default: no region selects it
  until its ini does. Settings: `[Jolt]` in `OpenSimDefaults.ini`; operator notes:
  `doc/JoltPhysics.md`; what differs from Legion's:
  `OpenSim/Region/PhysicsModules/Jolt/CONFLUENCE.md`. The
  `/features` page's Platform Overview lists which engines are actually
  present on a given deployment.
- **Meshmerizer** (the mesher BulletSim and Jolt use; from Tranquillity #289/#290/#292, 2026-10-15): a mesh's hull
  list and bounding hull stay with that mesh, so a cached mesh keeps its own hulls instead of the last decoded
  asset's; a physical and a non-physical request for the same small mesh get their own answers (mesh vs bounding
  box) and neither loses the asset the other needs; two threads building the same mesh no longer throw; a sculpt
  with its invert or mirror flag is built as the viewer shows it, and its cache key tells the flags apart.
- **`llCastRay`** returns up to 256 hits (SL's limit; upstream stopped at 16), and the script's own prim or linkset
  no longer takes places among the hits asked for (Tranquillity #294, both script engines).
- **Jolt never cooks a mesh or sculpt part as a native box, sphere or cylinder** (Tranquillity #378,
  2026-11-08): a mesh or sculpt whose prim shape happens to look like a box keeps its real shape.
- **Jolt matches ubODE in more places** (Tranquillity #388-#391, 2026-11-16): the viewer camera's collision ray
  is answered, so the camera no longer passes through walls; sitting on a part with no sit target seats the avatar
  on the clicked surface (`[Jolt] PhysicsSit`, default on); `llGetAccel` reports a physical prim's acceleration;
  a physical object waiting past a region edge with no neighbour keeps its body parked instead of losing it; linking
  or unlinking while a linkset rebuilds no longer races; a slow physics step is logged at once with what the region
  held, skipping a region's first ten steps.

### Concierge (region greeter)

An optional region module (`[Concierge] enabled = true`) that greets each
avatar arriving in a region. The welcome is chosen for who they are: a
returning resident, a brand-new resident (an account younger than
`new_resident_days`), a Trial Member, or a Hypergrid visitor, using
`[new]`, `[trial]` and `[hg]` sections in the text with everything else as
the default, and it can name them by display name, say how many people are
here, and mention the region, estate, owner and grid (`{displayname}`,
`{count}`, `{people}` ("1 person" / "3 people"), `{region}`, `{estate}`, `{owner}`, `{grid}`...). Unknown or stray
braces in a text are left as written, so a welcome can never fail to send.

Arrivals and departures can be announced in local chat, a departure is only
announced for someone whose arrival was, and estate owners and managers who are
online can be sent an instant message (with a teleport link to the region) when
a new resident, Trial Member or visitor arrives, at most once per avatar every
ten minutes. Anyone in the region can type `/4242 help` for private answers to
`who`, `info`, `rules`, `welcome` and `staff` (see `INWORLD_COMMANDS.md`).

Texts and switches are edited in the web portal, not in files: estate owners
under My Regions > Concierge (welcome, rules, and per-region on/off switches
for the module, the chat announcements and the manager messages, plus the
people last seen in that region over the past week), grid administrators under
Admin > Grid Settings > Concierge (the defaults every region falls back to).
They are stored with the other grid settings and read by each region from Robust
through a small `ConciergeServiceConnector`, so an edit reaches the region
within about a minute with no restart; if Robust can't be reached a region keeps
its last copy and its ini defaults.

The module can still replace the standard chat module to make say and shout
region-wide (`[Chat] enabled = false`); that is off unless deliberately chosen.
The password-protected XML-RPC welcome upload from the original module only
works with a private password set (the shipped `SECRET` is refused), and the
old flat welcome files still work when the portal has no text for a region.

A grid that has not written its own text still greets people: a built-in
welcome (with `[new]` and `[hg]` variants) and a short set of house rules are
used until the grid default is saved in the portal, where they are shown ready
to edit. An empty box means the same as never saved, so it can't silence
the greeting by accident; saving just `-` turns a message off on purpose, for
the whole grid or for one region. A region's own text always wins.

### InWorldz / Halcyon archives

OARs (and objects in IARs) written by InWorldz or another Halcyon-based grid load with their projector lights, their
materials and their physics shape types (2026-10-16). Halcyon kept these where OpenSim does not read them: a projector
in five shape elements of its own (it left the shape's ExtraParams out), each prim's normal/specular materials inline in
the prim rather than as assets, and the physics shape type (Prim / None / Convex Hull) on the shape. On load the
projector settings go onto the prim, the materials a face uses become material assets under their original ids (so the
faces keep them), and the physics shape type is kept - a part set to None stays walk-through. Stock OpenSim (and grids
built on it) drops all three. Also fixed on the way: materials stored on a prim in OpenSim's own older format were never
saved as assets, so they were lost at the next region restart.

### Region stability

Sim FPS auto-mitigation and stuck-region auto-restart (`SimProtection`)
is enabled on the live grid. Physics inputs are sanitized against
NaN/Infinity before being applied.

- **SimProtection pauses scripts instead of restarting them** (2026-10-25). During a low-FPS dip it suspends
  the region's scripts and resumes them `SecondsBeforeReenable` later (at least one check interval): each keeps
  its globals, state and listens, and events sent meanwhile run on resume. It used to switch the region's
  scripting off and on (as the Estate Debug tab's "Disable Scripts" does), which removes every script and
  recreates it, so each dip restarted every script from `state_entry`: teleporters, lifts, doors and radars
  lost their setup. Scripts an admin has disabled are left alone. Tested with YEngine and Phlox scripts.
- **SimProtection's stuck-region shutdown waits until the region has started** (2026-10-29). A region still
  loading its objects and scripts reads 0 FPS; the check used to count that, so regions slow to start (the
  whole grid starting at once) were shut down before they came up. Only a region that has finished starting
  and then stays at ~0 FPS for `MinutesBeforeZeroFPSRestart` is shut down now, and the log says "shutting
  down" (it used to say "restarting", but the simulator only exits).
- **Idle mode for empty regions** (2026-12-13, Tranquillity #780, **off by default**: `[RegionIdle] Enabled`).
  A region with no agents, no agent on its way and nothing moving (physical objects at rest, no keyframed
  motion) runs its heartbeat at `IdleFrameRate` (1 per second, 0.5 at the least) after `IdleAfterSeconds` (60)
  to save CPU. Physics keeps its timestep and scripts, timers and sensors keep their timing; backups and
  cleanup keep their schedule. Any arriving agent or object, an object becoming physical, or a script starting
  motion wakes it at once. `show idle` on the console lists each region; `llGetEnv("region_idle")` reports it.
  SimProtection does not treat an idle region's low FPS as lag (nor for 30 seconds after it wakes).

- **A region whose physics engine did not load refuses to start** (2026-10-21), with one fatal line naming
  what `[Startup] physics` asked for: a name in the wrong case is shown with the real one (`ubode` ->
  `ubODE`), an unknown name with the list of engines, a known engine that failed with a pointer to its own
  error. It used to reach "Startup complete" and then crash on its first heartbeat.

- **A grid-service outage no longer aborts scripts** (2026-10-13). When Robust is restarting or
  unreachable, the Groups, Offline IM, Experience and mute-list connectors answer "no reply" (as the
  service would for nothing found) instead of throwing into the calling script; as in Second Life, a
  backend hiccup makes a call fail, it doesn't stop the script. Since
  2026-10-14 YEngine itself also treats a network failure reaching a grid
  service (connection refused, reset, timeout) during an API call as a
  failed call: that event is dropped with a debug-channel note and the
  script keeps running, instead of "Script must be Reset to re-enable".
  The region's authentication connector likewise answers "not
  authenticated" when the service can't be reached.
- **The region process survives a failed avatar setup**: `ScenePresence`'s finalizer no longer touches
  other objects, so a presence whose construction failed can no longer take the whole region down when
  it is collected (2026-10-13).
- **Thread-safe Null data stores** (Tranquillity #222): the in-memory presence, authentication and
  avatar stores a standalone shares across its regions are locked.
- **Small fixes from the 2026-10-19/20 donor batches:** a line in an ad-hoc (multi-person, non-group)
  chat is no longer echoed back to its sender by the groups module (Tranquillity #346); an NPC cannot
  be created with an agent id a presence already holds (#346); a dynamic texture whose prim has gone
  logs its failed URL instead of throwing (opensim #68); host names in
  `OutboundDisallowForUserScriptsExcept` are looked up again every
  `OutboundDisallowForUserScriptsExceptRefreshMinutes` (default 30), so an excepted host on dynamic
  DNS keeps working (Tranquillity #336).
- **Small fixes from the 2026-11-08 and 11-12 donor batches:** a one-sided prim whose texture entry is set from
  a script keeps its look when face 0 becomes the default face (Tranquillity #374); the SQLite stores take
  their values as query parameters, and the authentication handler accepts only a UUID as a token (#376); a
  stalled REST-console long-poll no longer throws in the poll service thread (#382). An entry with spaces
  around the `|` in `OutboundDisallowForUserScripts` and its sibling lists is read again (opensim-master
  7a5950df3e had dropped the trim, so the second and later entries were ignored; fixed here 2026-11-08).
- **From Tranquillity's open PRs, 2026-11-25/26:** a region still loads when some of its stored rows cannot be read
  (a NULL in a prim column, an item or dynamic attributes that cannot be built): the unreadable item or prim is left
  out with a warning instead of the whole region starting empty, on MySQL, PostgreSQL and SQLite (#508, #539-#541).
  Search that finds nothing answers the viewer with an empty list instead of failing (#509); a landmark is read by
  key, so a short or reordered one still teleports (#516); a Jolt vehicle keeps its motor across a region border
  (#544); new inventories get a My Outfits folder (#537); a resident's display name is known as soon as they arrive
  (#504); the estate covenant is sent only when it changes (#517); Phlox sensors report up to 32 objects, as YEngine
  and Second Life (#514); a new region starts without a FlotsamCache.ini, with the cache's defaults in
  OpenSimDefaults.ini (#532); the first-start estate owner always gets a home (#536).
- **From the 2026-11-18 donor batch:** the LLSD login reply carries the region's size, so a viewer that reads it no
  longer takes a varregion as 256 m until it first moves (Tranquillity #395); SimulatorFeatures lists the region's
  script engines under `OpenSimExtras["ScriptEngines"]`, for a viewer's script editor (#401); and every HTTP and HTTPS
  listener binds to the configured address (#412, see HARDENING.md "Listening address").
  Batch 2: land sales hand the parcel over only once the money module has charged, a parcel stops being for sale
  when its sale is cancelled, group purchases need the deed ability and leave the group as owner, and estates
  without "allow land resell" keep selling to their managers (#405); group abilities are the union of every role a
  member holds, owners cannot be ejected or demoted by others, and the Owners title needs the role (#407); YEngine
  sets and reads `PRIM_CLICK_ACTION` / `PRIM_COLLISION_SOUND` and knows more SL constants (#403); three Phlox calls
  that answered wrongly in silence (`llGetVehicleFlags`, `llRezObjectWithParams` `REZ_POS`) are fixed (#404).
  Batch 3 (2026-11-22): the estate's "Disable scripts" pauses scripts and allowing them resumes each with its state,
  where every script used to restart from scratch (#400); scripted glTF (PBR) materials and overrides go through one
  shared store in the viewer's own format, so YEngine and Phlox follow SL's rules alike and Phlox's changes reach
  viewers at all (#402); ten more Phlox functions in SL's forms, among them `llFindNotecardTextCount`,
  `llSetParcelForSale` and the list forms of `llGetAttachedListFiltered` and `llTransferOwnership` (#409).

## Database

- **Full Unicode/emoji support on MySQL.** Every user-authored
  free-text column (prim names/hover text/descriptions, notecard and
  inventory names, land/parcel names, group charters/notices/roles,
  profile text, news, static pages, support tickets, events,
  experience names, display names, and more) stores real `utf8mb4`,
  not the legacy `utf8` (really 3-byte-max `utf8mb3`) or `latin1`
  charsets the original schema used, which reject any 4-byte character
  — emoji included. Applies automatically on upgrade: the migration
  framework converts existing tables in place the next time Robust/a
  region starts, no manual step required. PostgreSQL and SQLite never
  had this limitation.
- PostgreSQL's `UserAccounts` table carries the same `DisplayName`/
  `NameChanged`/`TOSDate` columns MySQL has.
- Asset name/description columns are widened (64→96 / 128 characters)
  to match MySQL across all three backends.
- Experience Tools has full PostgreSQL and SQLite implementations, not
  MySQL-only.
- **Every feature runs on SQLite, MySQL/MariaDB and PostgreSQL, in standalone and grid mode (owner
  requirement, closed 2026-09-27).** Native Marketplace, Region Hypergrid records (RegionHGService),
  Offline instant messages and Groups (data and search) all have SQLite and PostgreSQL backends
  alongside the original MySQL ones; the optional FSAssets disk asset store (an alternative to the
  default asset service) now has a SQLite backend too - the one remaining gap. Verified two ways:
  `Tools/fresh-clone-matrix.py` builds and boots a region on all six database x mode combinations from
  a fresh clone (`Tools/fresh-clone-matrix-expected.json` is empty - nothing fails to load), and
  `Tools/data-backend-check` exercises every method of every SQLite/PostgreSQL backend directly against
  a real database, now also MySQL (520 checks as of 2026-11-25: LIKE lookups with hostile text, a region that loads
  past damaged rows, FSAssets force import). See `SETUP.md`'s "Known gaps by database" table.
- **Lookups that take text from a request bind it and match it literally** (2026-11-25, Tranquillity #519, #522,
  #523, #525): grid users by id prefix (MySQL and PostgreSQL used to write the id into the statement), friends by
  text id, region names with `_`, `%` or a backslash, and the group search. SQLite region stores save objects again:
  a duplicate migration number since 2026-11-24 had kept their LinkNumber column from being added.
- **A fresh clone that selects the Jolt physics engine (`physics = Jolt`) actually gets it.** The Jolt
  projects are hand-maintained and outside the generated `OpenSim.sln`, so a plain `dotnet build
  OpenSim.sln` silently skipped them; a region configured for Jolt used to reach "Startup complete" and
  then crash on its first heartbeat with no physics engine loaded. README.md and SETUP.md document the
  one extra build command, and `Tools/fresh-clone-matrix.py` runs it as part of its own build step.

## Control-Plane Security Hardening

Remediation of a real responsible-disclosure writeup covering
unauthenticated vulnerabilities in stock OpenSimulator's inter-server
control plane — the region agent-create/object-create endpoints,
neighbour-hello handshake, friends messaging, and related HTTP
surface every grid runs, historically with no caller authentication
of its own. Operator guidance (what's protected, how to read a refusal,
multi-machine setup, deployment checklist) is in `HARDENING.md`.

- **`ControlPlaneAccess` trusted-host allowlist** — the region
  agent-create, region object-create, neighbour-hello, inter-region
  friends-messaging, and HG groups write endpoints now refuse any
  untrusted caller, and reject any request carrying an
  `X-SecondLife-Shard` header before checking the caller's address at
  all — closing a bypass where an in-world script running on the
  grid's own (and therefore trusted) region could otherwise reach
  these endpoints "from inside." Trust is auto-discovered with zero
  configuration required: loopback, this machine's own network
  interfaces and their default gateways (covers same-box deployments
  behind NAT, the common case for a single-server grid), and the
  resolved address of `[Const] BaseHostname` — every grid owner
  already sets that. `[Network]`/`[Security]` `ControlPlaneTrustedHosts`
  remains available for the genuine multi-box case. Every refusal logs a
  warning naming the offending address (throttled to one line per source
  and endpoint per minute so a scanner can't flood the log), and each
  process logs its trusted-address count at startup.
- **Profile JSON-RPC gate** — the sensitive profile methods (private
  notes, preferences/email, profile/interests/picks/classifieds/user-data
  writes and deletes) now refuse callers that aren't trusted control-plane
  hosts, answering "Method not found" and logging a throttled refusal.
  Public profile reads stay open across grids. Cost: a resident visiting
  another grid can't read or save private notes/preferences through that
  foreign region.
- **X-Forwarded-For trust fixed at the source** — the header is now
  only honored when the direct TCP peer is a trusted proxy, closing a
  source-IP spoofing gap that undermined every IP-based trust
  decision (including the allowlist above) without regressing
  legitimate reverse-proxy deployments. Since 2026-10-16 this is
  OpenSimulator's `[Network] XFFTrustedProxies` mechanism; unset, Confluence
  trusts loopback only (a proxy on the same host), as it did before.
  Since 2026-10-22 (opensim-master) a client's own `remote_addr` header is
  ignored too: the server sets it from the connection.
- **Credentials kept out of the logs** (Tranquillity #360, 2026-10-22) -
  Gloebit authorization codes and callback keys, secure session ids,
  remote admin and close-agent tokens, Hypergrid service and group access
  tokens, the Groups secret key, the web login key, DTLNSL's script access
  code, the IRC channel password and the DataSnapshot secret are no longer
  written to the log; SQLite connection strings are logged with the
  password masked, and HTTP client lines without the query string.
- **Friends-list-wipe / presence-spoof bug fixed** — cross-grid
  friendship deletion and online/offline presence-status matching
  used to compare a caller-supplied secret against a stored value via
  a raw substring check, not an exact match of the actual parsed
  fields; both now parse and compare the real UUID/secret components.
- **Map-tile handler DoS fixed** — a single failed request used to
  permanently leak an internal lock, wedging every subsequent map-tile
  request behind a 5-second timeout forever; now released
  unconditionally via try/finally.
- **Privileged instant-message gating** — a forced/silent-teleport IM
  dialog now requires the sender to be one of this grid's own trusted
  hosts, in both the region-local and cross-grid Hypergrid delivery
  paths; ordinary IMs are unaffected.
- **Hypergrid session hardening** — returning home to this grid now
  always requires a fresh login rather than accepting a replayed/forged
  travel request; a "you're already logged in, kill the old session"
  claim from a foreign caller must have its claimed home actually match
  the stored session before the old session is killed; the cross-grid
  logout endpoint now requires either a trusted caller or a real,
  currently-tracked session record rather than trusting a bare claim.
- **Hypergrid SSRF egress filtering** — outbound Hypergrid travel and
  verification callbacks refuse any target that resolves to a
  loopback/private/link-local/cloud-metadata address, closing a path
  where a crafted destination URL could turn this grid into a proxy
  into its own internal network.
- Plaintext login-key logging removed, and the Hypergrid service token
  is no longer logged either; OpenID's connector now ships
  commented-out by default in the example configs (a grid owner who
  wants it can still enable it explicitly).

## Included Add-on Modules

Under `addon-modules`. Generated into the solution but not necessarily
enabled by default.

- **Gloebit** — optional Gloebit economy integration. Two security
  hardening fixes beyond Gloebit's own published upstream: the
  enact/consume/cancel transaction callbacks now require a random
  per-transaction key (not just the transaction ID, which isn't
  secret), and the OAuth account-linking callback now validates a
  one-shot `state` value instead of trusting a caller-supplied agent
  ID alone - closes a real CSRF gap that let an attacker bind their
  own payment account to a victim's avatar.
- **GroupAutoInvite** — configurable automatic group invitations on
  arrival.
- **HoloPhysicsGuard** — reduces idle physics load when regions are
  empty.
- **OpenSimMarketplace** — portable Direct Delivery marketplace system.
- **OpenSimSearch** — external viewer search client, for anyone who
  wants to point at a separately-deployed compatible search server
  instead of the native Search Service.
- **OpenSimTide** — configurable tide and water-level simulation.
- **OpenSimWeather** — see "Weather" above.
- **RegionWeb** — per-region web pages, protected estate
  administration, an in-world LSL/OSSL compatibility reference, and its
  own avatar wallet portal (balance/statement, token purchases, admin
  dashboard, PayPal donations treated as a straight donation, not a
  currency purchase).

Detailed marketplace documentation:
`addon-modules/OpenSimMarketplace/README.md`.

For every in-world chat command available to avatars/estate managers
across the whole repo, see [`INWORLD_COMMANDS.md`](INWORLD_COMMANDS.md).

## MoneyServer

In-world virtual currency only — an alternate `IMoneyModule`
implementation for grid owners who prefer it over the native Currency
Service.

- MoneyServer, region currency module, and MySQL data wrapper.
- Viewer currency purchases without an external `currency.php` helper.
- Configurable daily, weekly, and monthly purchase limits.
- Idempotent confirmation UUID handling.
- Banker, transfer, group, email-lock, object-payment, upload-charge,
  and land-sale controls.
- Can run headless with a basic console, matching Robust/OpenSim.

The repository does not ship a live `bin/MoneyServer.ini`. Review the
included examples before production use.
