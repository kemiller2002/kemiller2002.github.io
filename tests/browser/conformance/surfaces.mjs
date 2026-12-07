// Declared conformance inventory for visual-engineering/UI-LAYOUT-INTERACTION@1.0.0
// (pinned at visual-engineering 8da8fbc) for kevinmmiller.us, the F#-generated
// static site in dist-v2/. Data only: routes, their enabled actions and the
// alignment groups the composition intends. Content-driven index links (one
// per post, project or role) are declared as action classes: every rendered
// instance must match the class and its own href is the expected destination.

export const STANDARD = Object.freeze({ id: "visual-engineering/UI-LAYOUT-INTERACTION", version: "1.0.0", source: "kemiller2002/visual-engineering@8da8fbc" });

const link = name => ({ role: "link", name });

const navigate = (id, name, destination, scope) =>
  ({ id, control: link(name), kind: "navigate", destination, scope, intent: `Navigate to ${destination}`, expectedOutcome: `URL becomes ${destination} and that page's level-one heading is shown` });

const jump = (id, name, hash) =>
  ({ id, control: link(name), kind: "anchor", destination: hash, intent: `Move to ${hash}`, expectedOutcome: `URL hash becomes ${hash} and the main landmark is in view` });

// A class of content-driven links; each instance's href is its destination.
// `hrefPrefix` narrows a class to links whose href starts with it, for
// classes whose names are content (post titles, section headings).
const indexClass = (id, pattern, intent, expectedOutcome, extra = {}) =>
  ({ id, control: link(pattern), kind: "class", intent, expectedOutcome, ...extra });

// A syndication resource: the destination is a file, not a page.
const feed = (id, name, destination, scope) =>
  ({ id, control: link(name), kind: "feed", destination, scope, intent: `Open ${destination}`, expectedOutcome: `href is ${destination} and it answers HTTP 200` });

// A control the F# search engine renders and drives through Limen. It exists
// only in some engine states, so its behaviour is asserted by echelon.spec.mjs
// against the real WebAssembly runtime rather than here.
const engine = (id, role, name, intent) =>
  ({ id, control: { role, name }, kind: "engine", scope: "main", intent, expectedOutcome: "Asserted by echelon.spec.mjs against the running engine" });

export const ROUTES = Object.freeze([
  // The brand link is the home destination and is current on the home page;
  // the primary navigation has no current item there.
  { id: "home", path: "/", heading: "Kevin M. Miller" },
  { id: "writing", path: "/blog/", current: "Writing", heading: "Writing" },
  { id: "search", path: "/search/", current: "Search", heading: "Search" },
  { id: "work", path: "/echelon-systems/", current: "Work", heading: "Echelon Foundry" },
  { id: "speaking", path: "/talks.html", current: "Speaking", heading: "Speaking" },
  { id: "about", path: "/about/", current: "About", heading: "About" },
  { id: "contact", path: "/contact/", current: "Contact", heading: "Contact" },
  { id: "speaker-bio", path: "/speaker-bio.html", current: "Speaking", heading: "Kevin M. Miller" },
  { id: "not-found", path: "/404.html", heading: "That page is not here." },
  { id: "post", path: "/2026/02/01/ai-cant-do.html", current: "Writing", heading: "When AI Fails, It’s Usually a Management Problem", representative: true }
]);

const headingOf = path => ROUTES.find(route => route.path === path)?.heading;

export const NEUTRAL = "/speaker-bio.html";

export const NAV_NAMES = Object.freeze(["Writing", "Search", "Work", "Speaking", "About", "Contact"]);

const NAV = [["Writing", "/blog/"], ["Search", "/search/"], ["Work", "/echelon-systems/"], ["Speaking", "/talks.html"], ["About", "/about/"], ["Contact", "/contact/"]];
const FOOTER = [["Writing", "/blog/"], ["Search", "/search/"], ["Speaking", "/talks.html"], ["About", "/about/"], ["Contact", "/contact/"]];

// Header (primary navigation) and footer render on every page.
export const CHROME = Object.freeze([
  jump("skip-link", "Skip to main content", "#main-content"),
  navigate("brand-home", "Kevin M. Miller", "/", "banner"),
  ...NAV.map(([name, destination]) => navigate(`nav-${name.toLowerCase()}`, name, destination, "primary")),
  ...FOOTER.map(([name, destination]) => navigate(`footer-${name.toLowerCase()}`, name, destination, "footer")),
  feed("footer-atom", "Atom feed", "/feed.xml", "footer"),
  feed("footer-rss", "RSS feed", "/rss.xml", "footer")
]);

const READ = indexClass("read-post", /^Read: .+/, "Open the named post", "Each instance names its post and its href resolves to that post (HTTP 200); the first instance is clicked and lands on the post");

// Cards and adjacent-article links are named by the post's own title.
const POST_TITLE = indexClass("post-by-title", /.+/, "Open the post named by its title", "Each instance's href is a published post (HTTP 200); the first is clicked and lands on it", { hrefPrefix: "/20" });

export const SURFACES = Object.freeze([
  { id: "chrome", path: "/* (shared header and footer on every page)", kind: "marketing", actions: CHROME, groups: [
    { id: "primary-nav", ruleId: "ULI-L10", relation: "centerline", edge: "center", widths: [1280], peers: NAV_NAMES.map(link), scope: "primary", rationale: "Primary navigation is one row at 1280px (it wraps below; label integrity is asserted at every width)" },
    { id: "footer-nav", ruleId: "ULI-L10", relation: "centerline", edge: "center", widths: [1280], peers: [...FOOTER.map(([name]) => name), "Atom feed", "RSS feed"].map(link), scope: "footer", rationale: "Footer destinations share one row at 1280px (they wrap below)" }
  ] },
  { id: "home", path: "/", kind: "marketing", actions: [
    navigate("home-read-writing", "Read the writing", "/blog/", "main"),
    navigate("home-search-archive", "Search the archive", "/search/", "main"),
    navigate("home-all-writing", "View all writing", "/blog/", "main"),
    navigate("home-search-every", "Search every essay", "/search/", "main"),
    navigate("home-all-work", "All current work", "/echelon-systems/", "main"),
    READ,
    POST_TITLE,
    ...[["Echelon Foundry", "https://echelonfoundry.com"], ["Ordo", "https://github.com/kemiller2002/ordo"], ["Praxis", "https://github.com/kemiller2002/praxis"], ["Forma, Folio + Limen", "https://github.com/kemiller2002/forma"]]
      .map(([name, href]) => ({ id: `home-work-${name.toLowerCase().replace(/[^a-z]+/g, "-")}`, control: link(name), kind: "external", destination: href, scope: "main", intent: `Open ${href}`, expectedOutcome: `href is ${href} (availability not asserted)` })),
    indexClass("about-role", /^About: .+/, "Read about the named role on the About page", "Each instance names its role and resolves to /about/"),
    navigate("home-speaking", "Speaking", "/talks.html", "main"),
    navigate("home-about", "About", "/about/", "main"),
    navigate("home-contact", "Contact", "/contact/", "main")
  ], groups: [
    { id: "hero-actions-row", ruleId: "ULI-L10", relation: "top-edge", edge: "top", widths: [390, 768, 1280], peers: [link("Read the writing"), link("Search the archive")], rationale: "Hero calls to action share one row from 390px" },
    { id: "closing-actions-row", ruleId: "ULI-L10", relation: "top-edge", edge: "top", widths: [390, 768, 1280], peers: [link("Speaking"), link("About"), link("Contact")], scope: "main", rationale: "Closing actions share one row from 390px" }
  ] },
  { id: "writing", path: "/blog/", kind: "marketing", actions: [
    navigate("writing-search", "Search the writing", "/search/", "main"),
    feed("writing-atom", "Subscribe (Atom)", "/feed.xml", "main"),
    feed("writing-rss", "Subscribe (RSS)", "/rss.xml", "main"),
    indexClass("writing-year", /^\d{4}: /, "Jump to the named year", "Each instance targets that year's section on this page", { hrefPrefix: "#writing-" }),
    indexClass("writing-back-to-years", /^Back to years from \d{4}$/, "Return to the year list", "Each instance names its year and targets #archive-years on this page", { hrefPrefix: "#archive-years" }),
    READ
  ], groups: [] },
  { id: "search", path: "/search/", kind: "product", actions: [
    engine("search-clear", "button", "Clear", "Empty the query"),
    engine("search-retry", "button", "Try again", "Request the index again after a failure"),
    engine("search-clear-empty", "button", "Clear the search", "Leave the no-results state"),
    engine("search-archive", "link", "writing archive", "Fall back to the archive when search cannot help"),
    { ...engine("search-result", "link", /.+/, "Open a search result (each href is a published post)"), hrefPrefix: "/20" }
  ], groups: [] },
  { id: "work", path: "/echelon-systems/", kind: "marketing", actions: [
    indexClass("explore-system", /^Explore: .+/, "Open the named system's repository", "Each instance names its system and links to an https destination"),
    { ...navigate("work-echelon-foundry", "Explore Echelon Foundry", "https://echelonfoundry.com", "main"), kind: "external", intent: "Open echelonfoundry.com", expectedOutcome: "href is https://echelonfoundry.com (availability not asserted)" }
  ], groups: [] },
  { id: "speaking", path: "/talks.html", kind: "marketing", actions: [
    navigate("speaking-invite", "Invite Kevin to speak", "/contact/", "main"),
    indexClass("discuss-talk", /^Discuss this talk: .+/, "Discuss the named talk", "Each instance names its talk and resolves to /contact/")
  ], groups: [] },
  { id: "about", path: "/about/", kind: "marketing", actions: [
    navigate("about-writing", "Writing", "/blog/", "main"),
    navigate("about-work", "Work", "/echelon-systems/", "main"),
    navigate("about-contact", "Contact", "/contact/", "main")
  ], groups: [] },
  { id: "contact", path: "/contact/", kind: "marketing", actions: [
    ...[["Echelon Foundry", "https://echelonfoundry.com"], ["LinkedIn", "https://www.linkedin.com/in/kemiller2002"], ["GitHub", "https://github.com/kemiller2002/"]]
      .map(([name, href]) => ({ id: `contact-${name.toLowerCase().replace(/\s+/g, "-")}`, control: link(name), kind: "external", destination: href, scope: "main", intent: `Open ${href}`, expectedOutcome: `href is ${href} (availability not asserted)` }))
  ], groups: [] },
  { id: "speaker-bio", path: "/speaker-bio.html", kind: "marketing", actions: [
    navigate("bio-view-talks", "View talks", "/talks.html", "main"),
    navigate("bio-speaking-inquiries", "Speaking inquiries", "/contact/", "main")
  ], groups: [
    { id: "bio-actions-row", ruleId: "ULI-L10", relation: "top-edge", edge: "top", widths: [390, 768, 1280], peers: [link("View talks"), link("Speaking inquiries")], rationale: "Speaker-bio actions share one row from 390px" },
    { id: "bio-actions-stack", ruleId: "ULI-L10", relation: "left-edge", edge: "left", widths: [320], peers: [link("View talks"), link("Speaking inquiries")], rationale: "Speaker-bio actions stack on one left edge at 320px" }
  ] },
  { id: "not-found", path: "/404.html", kind: "marketing", actions: [
    navigate("404-home", "Go home", "/", "main"),
    navigate("404-writing", "Browse writing", "/blog/", "main")
  ], groups: [
    { id: "not-found-actions", ruleId: "ULI-L10", relation: "top-edge", edge: "top", widths: [320, 390, 768, 1280], peers: [link("Go home"), link("Browse writing")], rationale: "Recovery actions share one row" }
  ] },
  { id: "post", path: "/2026/02/01/ai-cant-do.html (representative of every post)", kind: "marketing", actions: [
    navigate("post-all-essays", "All essays", "/blog/", "main"),
    indexClass("post-year", /^Essays from \d{4}$/, "Open the archive at the post's year", "Resolves to /blog/ at that year's section (HTTP 200)"),
    navigate("post-search", "Search the writing", "/search/", "main"),
    indexClass("post-outline", /.+/, "Move to a section of the post", "Each instance targets a heading on this page", { hrefPrefix: "#", scope: "main" }),
    READ,
    POST_TITLE,
    navigate("post-archive", "Writing archive", "/blog/", "main")
  ], groups: [] }
]);

export const surfaceForRoute = route => SURFACES.find(surface => surface.id === route.id);

export const declaredActionsFor = route => [
  ...CHROME.map(action => ({ ...action, surfaceId: "chrome" })),
  ...(surfaceForRoute(route)?.actions ?? []).map(action => ({ ...action, surfaceId: route.id }))
];

export { headingOf };

// Legacy posts duplicated under two routes with the same title (pre-existing
// content debt, tracked in the Praxis backlog). Their "Read: <title>" and
// bare-title names repeat for two destinations; every other name must map to
// one destination.
export const DUPLICATE_TITLES = Object.freeze([
  "The Coffee Queue: How Developers Solve Real Problems",
  "Looking back at C#",
  "Indy.Code()",
  "I'm out of Range? You're out of Range!",
  "Where's The Scope",
  "Non Failing Scripts",
  "The Book Of F#"
]);

// Historical post content that links two different examples with the same
// visible text (pre-existing content debt, published under two routes).
export const KNOWN_CONTENT_NAMES = Object.freeze({
  "/2014/03/20/Where-s-The-Scope.html": ["Running Example"],
  "/2014/03/20/wheres-the-scope.html": ["Running Example"],
  "/2016/03/21/Project-Oxford---Image-Text-Detection.html": ["here"],
  "/2015/04/25/Compile-Time-Stored-Procedures.html": ["here"],
  "/2015/03/30/i-thought-you-were-the-new-method.html": ["here"]
});
