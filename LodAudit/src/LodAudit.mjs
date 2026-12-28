/*!
 * Cities: Skylines II UI Module
 *
 * Id: LodAudit
 * Author: Cubanbread
 * Version: 1.0.0
 * Dependencies:
 */
const React = window.React;
const { bindValue, useValue, trigger } = window["cs2/api"];
const { useState, useEffect } = React;
const h = React.createElement;

const GROUP = "lodAudit";
const visible$ = bindValue(GROUP, "visible", false);
const status$ = bindValue(GROUP, "status", "{}");
const page$ = bindValue(GROUP, "page", "{}");

const COLORS = {
  panel: "rgba(24, 33, 43, 0.97)", line: "rgba(255, 255, 255, 0.12)", stripe: "rgba(255, 255, 255, 0.04)",
  text: "#e6edf3", dim: "#9fb0bf", accent: "#4bc3f1", button: "rgba(255, 255, 255, 0.10)", hover: "rgba(75, 195, 241, 0.35)",
  "NO LODS": "#ff6b5e", "LAST LOD": "#ffb03a", LOD0: "#f3e05a", "SUB OBJECTS": "#d59bff", EFFECTS: "#7fe0a0",
};
const FLAGS = ["NO LODS", "LAST LOD", "LOD0", "SUB OBJECTS", "EFFECTS"];

const parse = (text) => {
  try { return JSON.parse(text) || {}; } catch (e) { return {}; }
};
const number = (n) => String(n).replace(/\B(?=(\d{3})+$)/g, ",");

let TextInput = null; // the game's own text box; filled in by the registrar
const { Scrollable } = window["cs2/ui"] || {}; // the game's own scrolling list

const rowStyle = { display: "flex", flexDirection: "row", alignItems: "center" };
const cell = (width, extra) => ({
  width: `${width}rem`, flexShrink: 0, paddingLeft: "6rem", paddingRight: "6rem", boxSizing: "border-box",
  overflow: "hidden", whiteSpace: "nowrap", textOverflow: "ellipsis", ...extra,
});

function Btn({ label, onClick, on, width, disabled }) {
  const [hover, setHover] = useState(false);
  return h("div", {
    onClick: disabled ? undefined : onClick,
    onMouseEnter: () => setHover(true),
    onMouseLeave: () => setHover(false),
    style: {
      ...rowStyle, justifyContent: "center", flexShrink: 0, height: "28rem", marginRight: "6rem", paddingLeft: "10rem", paddingRight: "10rem",
      boxSizing: "border-box", width: width ? `${width}rem` : undefined, borderRadius: "4rem", fontSize: "14rem", whiteSpace: "nowrap",
      pointerEvents: "auto", cursor: "pointer", opacity: disabled ? 0.35 : 1, color: on ? "#10202c" : COLORS.text,
      backgroundColor: on ? COLORS.accent : hover && !disabled ? COLORS.hover : COLORS.button,
    },
  }, label);
}

function SearchBox({ value, onChange }) {
  const props = {
    value, type: "text", placeholder: "Search name, mod, author or ID",
    onChange: (e) => onChange(((e && e.target && e.target.value) || "").replace(/[\r\n]/g, "")),
    style: { width: "100%", height: "100%", border: "none", backgroundColor: "transparent", color: COLORS.text, fontSize: "14rem" },
  };
  const focus = window["cs2/input"];
  if (TextInput && focus && focus.FOCUS_DISABLED) props.focusKey = focus.FOCUS_DISABLED;
  return h("div", {
    style: {
      ...rowStyle, width: "300rem", height: "28rem", flexShrink: 0, marginRight: "6rem", paddingLeft: "8rem", paddingRight: "8rem",
      boxSizing: "border-box", borderRadius: "4rem", backgroundColor: "rgba(0, 0, 0, 0.35)", pointerEvents: "auto",
    },
  }, h(TextInput || "input", props));
}

function Header({ cols, query, setQuery }) {
  return h("div", { style: { ...rowStyle, height: "42rem", borderBottom: `1rem solid ${COLORS.line}`, fontSize: "13rem", color: COLORS.dim } },
    cols.map((c) => h("div", {
      key: c.title,
      onClick: c.sort ? () => setQuery({ sort: c.sort, desc: query.sort === c.sort ? !query.desc : !c.textual, page: 0 }) : undefined,
      style: cell(c.width, {
        textAlign: c.right ? "right" : "left", pointerEvents: "auto", cursor: c.sort ? "pointer" : "default",
        color: query.sort === c.sort && c.sort ? COLORS.accent : COLORS.dim,
      }),
    },
    h("div", null, c.title + (c.sort && query.sort === c.sort ? (query.desc ? " (high)" : " (low)") : "")),
    h("div", { style: { fontSize: "11rem", height: "14rem", opacity: 0.75 } }, c.unit || ""))));
}

const lodColumn = (level) => ({
  title: `LOD${level}`, unit: "triangles", sort: `lod${level}`, width: 86, right: true,
  render: (r) => (level < r.lods.length ? number(r.lods[level]) : "-"),
});

function columns(view, copied, copy, showAssets) {
  const id = {
    title: "Mod ID", sort: "id", width: 215,
    render: (r) => h("div", { style: rowStyle },
      h("div", { style: { width: "66rem", flexShrink: 0, color: COLORS.accent } }, r.id),
      h(Btn, { label: copied === r.id ? "Copied" : "Copy", width: 62, onClick: () => copy(r.id) }),
      h(Btn, { label: "Open", width: 56, onClick: () => trigger(GROUP, "open", r.id) })),
  };
  const lods = [0, 1, 2, 3].map(lodColumn);
  const far = { title: "Last LOD", unit: "triangles", sort: "far", width: 110, right: true, strong: true, render: (r) => (r.lods.length ? number(r.lods[r.lods.length - 1]) : "-") };
  const extra = [
    { title: "Sub Objects", unit: "count", sort: "parts", width: 125, right: true, render: (r) => number(r.parts) },
    { title: "Effects", unit: "count", sort: "effects", width: 105, right: true, render: (r) => number(r.effects) },
    { title: "Textures", unit: "whole mod", sort: "textures", width: 120, right: true, dim: view !== "mods", render: (r) => `${number(r.textures)} MB` },
  ];
  if (view === "mods") {
    return [
      { title: "Mod", sort: "name", textual: true, width: 326, render: (r) => r.name + (r.on ? "" : "  (off)") },
      { title: "Author", sort: "kind", textual: true, width: 150, dim: true, render: (r) => r.kind },
      id, ...lods, far, ...extra,
      { title: "Assets", sort: "count", width: 95, right: true, render: (r) => number(r.count) },
      { title: "Flagged", sort: "bad", width: 105, right: true, render: (r) => number(r.bad) },
      { title: "", width: 100, render: (r) => h(Btn, { label: "Assets", onClick: () => showAssets(r.id) }) },
    ];
  }
  return [
    { title: "Asset", sort: "name", textual: true, width: 276, render: (r) => r.name },
    { title: "Type", sort: "kind", textual: true, width: 90, dim: true, render: (r) => r.kind },
    { title: "Mod", sort: "mod", textual: true, width: 200, dim: true, render: (r) => r.mod + (r.on ? "" : "  (off)") },
    id, ...lods, far, ...extra,
    { title: "Problem", sort: "problem", textual: true, width: 249, render: (r) => h("div", { style: { color: COLORS[r.flags[0]] || COLORS.dim } }, r.flags.join(" + ") || r.note || "") },
  ];
}

function Table({ page, query, setQuery, showAssets }) {
  const [copied, setCopied] = useState("");
  const copy = (id) => { trigger(GROUP, "copy", id); setCopied(id); };
  const cols = columns(page.view, copied, copy, showAssets);
  return h("div", { style: { display: "flex", flexDirection: "column" } },
    h(Header, { cols, query, setQuery }),
    // The key starts a new page, sort or search at the top of the list again.
    h("div", { style: { height: "810rem", overflow: "hidden" } }, h(Scrollable || "div", { key: JSON.stringify(query), ...(Scrollable ? { vertical: true, trackVisibility: "always" } : {}), style: { width: "100%", height: "100%" } },
      page.rows.length === 0 ? h("div", { style: { padding: "20rem", color: COLORS.dim } }, "Nothing matches.") : null,
      page.rows.map((r, i) => h("div", { key: i, style: { ...rowStyle, height: "30rem", flexShrink: 0, backgroundColor: i % 2 ? COLORS.stripe : "transparent" } },
        cols.map((c) => h("div", {
          key: c.title,
          style: cell(c.width, { textAlign: c.right ? "right" : "left", color: c.dim ? COLORS.dim : COLORS.text, fontWeight: c.strong ? "bold" : "normal" }),
        }, c.render(r))))))));
}

function AuditPanel() {
  const visible = useValue(visible$);
  const status = parse(useValue(status$));
  const page = parse(useValue(page$));
  const [query, setState] = useState({ view: "assets", sort: "far", desc: true, search: "", flagged: false, active: false, page: 0 });
  const setQuery = (change) => setState((q) => ({ ...q, ...change }));
  useEffect(() => { trigger(GROUP, "query", JSON.stringify(query)); }, [query]);
  if (!visible) return null;

  const ready = status.phase === "ready" && page.rows;
  const setView = (view) => setQuery({ view, sort: "far", desc: true, page: 0 });
  const showAssets = (id) => setQuery({ view: "assets", search: id, sort: "far", desc: true, page: 0 });
  let message = "Starting...";
  if (status.phase === "scanning") message = `Reading mods... ${number(status.done)} of ${number(status.total)}`;
  if (status.phase === "error") message = `The scan failed: ${status.message}`;

  return h("div", {
    style: {
      position: "absolute", left: "50%", top: "60rem", width: "1876rem", marginLeft: "-938rem", padding: "14rem", boxSizing: "border-box", zIndex: 100,
      display: "flex", flexDirection: "column", borderRadius: "8rem", backgroundColor: COLORS.panel, color: COLORS.text, fontSize: "14rem", pointerEvents: "auto",
    },
  },
  h("div", { style: { ...rowStyle, marginBottom: "10rem" } },
    h("div", { style: { fontSize: "20rem", fontWeight: "bold", flexGrow: 1 } }, "LOD Audit: triangles, sub objects, effects, textures"),
    h(Btn, { label: "Rescan", onClick: () => trigger(GROUP, "rescan"), disabled: status.phase === "scanning" }),
    h(Btn, { label: "Close", onClick: () => trigger(GROUP, "toggle") })),
  h("div", { style: { ...rowStyle, marginBottom: "8rem" } },
    h(Btn, { label: "All assets", on: query.view === "assets", onClick: () => setView("assets") }),
    h(Btn, { label: "By mod", on: query.view === "mods", onClick: () => setView("mods") }),
    h("div", { style: { width: "16rem", flexShrink: 0 } }),
    h(SearchBox, { value: query.search, onChange: (search) => setQuery({ search, page: 0 }) }),
    h(Btn, { label: "Clear", onClick: () => setQuery({ search: "", page: 0 }), disabled: !query.search }),
    h("div", { style: { width: "16rem", flexShrink: 0 } }),
    h(Btn, { label: "Only problems", on: query.flagged, onClick: () => setQuery({ flagged: !query.flagged, page: 0 }) }),
    h(Btn, { label: "Only switched-on mods", on: query.active, onClick: () => setQuery({ active: !query.active, page: 0 }) })),
  ready
    ? h(Table, { page, query, setQuery, showAssets })
    : h("div", { style: { ...rowStyle, justifyContent: "center", height: "852rem", fontSize: "18rem" } }, message),
  ready ? h("div", { style: { ...rowStyle, marginTop: "8rem" } },
    h(Btn, { label: "Previous", disabled: page.page === 0, onClick: () => setQuery({ page: page.page - 1 }) }),
    h(Btn, { label: "Next", disabled: page.page >= page.pages - 1, onClick: () => setQuery({ page: page.page + 1 }) }),
    h("div", { style: { flexGrow: 1, color: COLORS.dim, marginLeft: "6rem" } },
      `Page ${number(page.page + 1)} of ${number(page.pages)}, ${number(page.total)} ${page.view === "mods" ? "mods" : "assets"}`
      + (status.unsubscribed ? `, ${number(status.unsubscribed)} ${status.unsubscribed === 1 ? "mod" : "mods"} unsubscribed this session` : "")
      + (status.errors ? `, ${number(status.errors)} files could not be read (see LodAudit.log)` : "")),
    FLAGS.map((f, i) => h("div", { key: f, style: { ...rowStyle, marginLeft: "18rem", fontSize: "13rem", whiteSpace: "nowrap" } },
      h("div", { style: { color: COLORS[f], marginRight: "6rem" } }, f),
      h("div", { style: { color: COLORS.dim } }, [
        `LOD0 only, over ${number(status.farLimit)}`, `over ${number(status.farLimit)} triangles`, `over ${number(status.closeLimit)} triangles`,
        `over ${number(status.partsLimit)}`, `over ${number(status.effectsLimit)} (lights, sounds, VFX)`][i])))) : null);
}

function OpenButton() {
  return h(Btn, { label: "LOD", onClick: () => trigger(GROUP, "toggle") });
}

const register = (registry) => {
  const inputs = registry.registry && registry.registry.get && registry.registry.get("game-ui/common/input/text/text-input.tsx");
  TextInput = (inputs && inputs.TextInput) || null;
  registry.append("Menu", AuditPanel);
  registry.append("GameTopLeft", OpenButton);
  registry.append("Game", AuditPanel);
};

export const hasCSS = false;
export default register;
