const fs = await import("node:fs/promises");
const ROOT = process.env.EVGEN_ROOT;
function evOf(e) {
  const keep = ["minYear","timeoutYears","fallback","cooldownYears","treasuryRatioMax","treasuryRatioMin","giniMin","giniMax","atWar","phase","onlyPlayer","variantGroup","rarityWeight"];
  const out = { id: e.id, family: e.family };
  for (const k of keep) if (e.c[k] !== undefined) out[k] = e.c[k];
  out.options = [{ key: "opt1", ...e.o1 }, { key: "opt2", ...e.o2 }];
  return out;
}
const SUF = ["","_desc","_opt1","_opt1_desc","_res1","_opt2","_opt2_desc","_res2"];
async function appendLocale(file, lines) {
  let t = await fs.readFile(file, "utf8");
  const idx = t.lastIndexOf("\n}");
  const body = lines.join("\n").replace(/,$/, "");
  t = t.slice(0, idx) + "," + "\n" + body + t.slice(idx);
  await fs.writeFile(file, t, "utf8");
}
export async function appendBatch(shardName, B) {
  const file = ROOT + "/" + shardName;
  let shard;
  try { shard = JSON.parse(await fs.readFile(file, "utf8")); } catch { shard = { events: [] }; }
  for (const e of B) shard.events.push(evOf(e));
  await fs.writeFile(file, JSON.stringify(shard, null, 2) + "\n", "utf8");
  const cn = [], en = [];
  for (const e of B) for (let i = 0; i < 8; i++) {
    const k = "ev_" + e.id + SUF[i];
    cn.push("    " + JSON.stringify(k) + ":  " + JSON.stringify(e.cn[i]) + ",");
    en.push("    " + JSON.stringify(k) + ":  " + JSON.stringify(e.en[i]) + ",");
  }
  await appendLocale(ROOT + "/Locales/ch.json", cn);
  await appendLocale(ROOT + "/Locales/en.json", en);
  const chk = JSON.parse(await fs.readFile(file, "utf8"));
  const main = JSON.parse(await fs.readFile(ROOT + "/events.json", "utf8"));
  const ids = new Set(main.events.map(e => e.id));
  const dup = [];
  for (const e of chk.events) { if (ids.has(e.id)) dup.push(e.id); ids.add(e.id); }
  return { events: chk.events.length, dup };
}
