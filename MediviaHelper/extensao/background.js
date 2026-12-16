// Cebolão Twitch Drops
// A cada minuto pergunta ao Cebolão (programa no próprio computador) se a caixinha "Twitch Drops" está marcada.
// Se estiver: confere se alguma aba do Chrome tem uma live de Medivia Online no ar; se não tiver,
// abre (numa aba em segundo plano, sem tirar o foco de nada) uma live da categoria Medivia Online, de preferência com drops.

const CEBOLAO = "http://127.0.0.1:47615/twitch-drops";
const GAME = "Medivia Online";
const GAME_SLUG = "medivia-online";
const CLIENT_ID = "kimne78kx3ncx6brgo4mv6wki5h1ko"; // cliente público do site da Twitch
// primeiro pedaço do endereço que NÃO é nome de canal
const NOT_CHANNEL = new Set(["directory", "videos", "settings", "drops", "inventory", "search", "downloads", "jobs", "p",
  "subscriptions", "wallet", "friends", "messages", "following", "turbo", "store", "prime", "login", "signup", "moderator",
  "popout", "embed", "u", "team", "broadcast", "creatorcamp", "event", "products", "bits", "redeem", "payments", ""]);

let running = false, runningSince = 0, soon = null, closedByUser = false;

chrome.runtime.onInstalled.addListener(start);
// o Chrome reabriu: os números das abas mudam, então a aba guardada não é mais a nossa (podia ser uma aba sua)
chrome.runtime.onStartup.addListener(async () => {
  await chrome.storage.local.remove(["tabId", "watchTab", "lastLogin", "strikes"]);
  start();
});
chrome.alarms.onAlarm.addListener(a => { if (a.name === "check") check(); });
// fechou a aba da live (ou a janelinha dela): não espera o minuto, confere em seguida
chrome.tabs.onRemoved.addListener(async tabId => {
  const { tabId: own, watchTab } = await chrome.storage.local.get(["tabId", "watchTab"]);
  if (tabId !== own && tabId !== watchTab) return;
  await chrome.storage.local.remove(tabId === own ? ["tabId", "lastLogin", "strikes", "watchTab"] : ["watchTab", "lastLogin"]);
  closedByUser = true;
  clearTimeout(soon);
  soon = setTimeout(check, 3000);
});
start();

function start() {
  chrome.alarms.get("check", a => { if (!a) chrome.alarms.create("check", { periodInMinutes: 1 }); });
  check();
}

// ------------------------------------------------------------------ conversa com o Cebolão
async function askCebolao() {
  try {
    const r = await fetch(CEBOLAO, { cache: "no-store", signal: AbortSignal.timeout(5000) });
    return await r.json();
  } catch {
    return null; // Cebolão fechado
  }
}

function tell(msg) {
  fetch(CEBOLAO + "?log=" + encodeURIComponent(msg), { cache: "no-store" }).catch(() => {});
}

function badge(text, color) {
  chrome.action.setBadgeText({ text });
  if (color) chrome.action.setBadgeBackgroundColor({ color });
}

// ------------------------------------------------------------------ rotina principal
async function check() {
  if (running && Date.now() - runningSince < 3 * 60_000) return; // (se travou mais de 3 minutos, roda de novo)
  running = true;
  runningSince = Date.now();
  try {
    const st = await askCebolao();
    if (!st) { badge("", null); chrome.action.setTitle({ title: "Cebolão Twitch Drops: Cebolão fechado" }); return; }
    // o Cebolão foi atualizado e já salvou a extensão nova na pasta: recarrega (uma vez por versão)
    const mine = chrome.runtime.getManifest().version;
    if (st.version && st.version !== mine) {
      const { reloadedFor } = await chrome.storage.local.get("reloadedFor");
      if (reloadedFor !== st.version) {
        await chrome.storage.local.set({ reloadedFor: st.version });
        tell(`extensão atualizada (${mine} → ${st.version})`);
        chrome.runtime.reload();
        return;
      }
    }
    if (!st.enabled) { badge("off", "#777"); chrome.action.setTitle({ title: "Cebolão Twitch Drops: desligado no Cebolão" }); return; }

    const ok = await findWatching();
    if (ok) {
      badge("ON", "#2e9e44");
      chrome.action.setTitle({ title: `Cebolão Twitch Drops: assistindo ${ok.login}` });
      chrome.tabs.update(ok.tab.id, { autoDiscardable: false }).catch(() => {});
      await chrome.storage.local.set({ watchTab: ok.tab.id });
      const last = (await chrome.storage.local.get("lastLogin")).lastLogin;
      if (last !== ok.login) { await chrome.storage.local.set({ lastLogin: ok.login }); tell(`assistindo ${ok.login} (Medivia Online, no ar)`); }
      if (ok.tab.id === (await ownTab())?.id) await keepPlaying(ok.tab.id);
      return;
    }
    badge("...", "#c87a00");
    if (closedByUser) { closedByUser = false; tell("a aba da live foi fechada, abrindo outra"); }
    await openLive();
  } catch (e) {
    tell("erro: " + (e && e.message ? e.message : e));
  } finally {
    running = false;
  }
}

function channelOf(url) {
  try {
    const u = new URL(url);
    if (!/(^|\.)twitch\.tv$/.test(u.hostname)) return null;
    const first = u.pathname.split("/")[1]?.toLowerCase() ?? "";
    if (NOT_CHANNEL.has(first) || !/^[a-z0-9_]{2,25}$/.test(first)) return null;
    return first;
  } catch { return null; }
}

/** Alguma aba com live de Medivia Online no ar? Devolve { tab, login } ou null. */
async function findWatching() {
  const tabs = await chrome.tabs.query({ url: ["*://*.twitch.tv/*"] });
  const list = tabs.map(t => ({ tab: t, login: channelOf(t.url || t.pendingUrl || "") })).filter(x => x.login);

  const own = await ownTab();
  let info = null;
  if (list.length > 0) { try { info = await gqlChannels(list.map(x => x.login)); } catch { info = null; } }

  let found = null;
  for (const x of list) {
    let live, fromPage = false;
    if (info && x.login in info) live = info[x.login];
    else if (x.tab.discarded || x.tab.status !== "complete") live = null; // não dá para ler a página agora
    else { live = await pageSaysMediviaLive(x.tab.id); fromPage = true; } // sem resposta da Twitch: lê a própria página
    if (live === false && own && x.tab.id === own.id) {
      // lendo a página, a Twitch pode ainda estar carregando: só fecha na 2ª vez seguida
      if (fromPage) {
        const { strikes = 0 } = await chrome.storage.local.get("strikes");
        await chrome.storage.local.set({ strikes: strikes + 1 });
        if (strikes < 1) continue;
      }
      // a live da aba da extensão saiu do ar (ou mudou de jogo): fecha a aba (e a janelinha)
      await closeOwnTab(own, `a live de ${x.login} saiu do ar (ou mudou de jogo), fechei a aba`);
      continue;
    }
    if (live && own && x.tab.id === own.id) await chrome.storage.local.set({ strikes: 0 });
    if (live && !x.tab.discarded && !found) found = x; // aba "dormindo" não está tocando nada
  }
  // aba da extensão que nem é mais de um canal (ex.: a Twitch levou para outra página): fecha também
  if (own && !channelOf(own.url || own.pendingUrl || "") && !own.url?.includes("/directory/"))
    await closeOwnTab(own, "a aba da live não estava mais numa live, fechei");
  return found;
}

async function closeOwnTab(tab, msg) {
  // limpa antes de fechar, para o onRemoved não achar que foi o usuário que fechou
  await chrome.storage.local.remove(["tabId", "lastLogin", "strikes", "watchTab"]);
  try { await chrome.tabs.remove(tab.id); } catch { } // a última aba fecha a janelinha junto
  tell(msg);
}

/** Aba da extensão (dentro da janelinha dela), se ainda existir. */
async function ownTab() {
  const { tabId } = await chrome.storage.local.get("tabId");
  if (!tabId) return null;
  try {
    const t = await chrome.tabs.get(tabId);
    // só é nossa se for da Twitch e estiver sozinha na janelinha (depois de reabrir o Chrome o número pode ser de uma aba sua)
    const alone = (await chrome.tabs.query({ windowId: t.windowId })).length === 1;
    if (/(^|\.)twitch\.tv\//.test(new URL(t.url || t.pendingUrl || "about:blank").hostname + "/") && alone) return t;
  } catch { }
  await chrome.storage.local.remove("tabId");
  return null;
}

/** Leva a aba da extensão para o endereço; sem aba, cria uma janelinha separada sem foco (não atrapalha o que está aberto). */
async function goTo(url) {
  let tab = await ownTab();
  if (tab) {
    tab = await chrome.tabs.update(tab.id, { url });
  } else {
    const w = await chrome.windows.create({ url, focused: false, state: "normal", width: 640, height: 400, left: 0, top: 0 });
    tab = w.tabs[0];
  }
  await chrome.tabs.update(tab.id, { autoDiscardable: false, muted: true }).catch(() => {});
  await chrome.storage.local.set({ tabId: tab.id });
  return tab;
}

/** Espera o vídeo começar (o Chrome só toca vídeo em janela visível) e depois minimiza a janelinha. */
async function startAndHide(tab) {
  for (let i = 0; i < 20; i++) {
    await new Promise(r => setTimeout(r, 1500));
    const playing = await run(tab.id, () => {
      const v = document.querySelector("video");
      if (!v) return false;
      if (v.paused) v.play().catch(() => {});
      return !v.paused && v.readyState >= 2;
    });
    if (playing) break;
  }
  try {
    const t = await chrome.tabs.get(tab.id);
    const w = await chrome.windows.get(t.windowId);
    // só minimiza se for a janelinha da extensão (uma aba sozinha), nunca a janela do usuário
    if ((await chrome.tabs.query({ windowId: w.id })).length === 1 && w.state !== "minimized")
      await chrome.windows.update(w.id, { state: "minimized" });
  } catch { }
}

/** Abre uma live da categoria Medivia Online (de preferência com drops). */
async function openLive() {
  let logins = [];
  try { logins = await gqlStreams(true); } catch { }
  if (logins.length === 0) { try { logins = await gqlStreams(false); } catch { } }

  if (logins.length === 0) {
    // sem resposta da Twitch: abre a página da categoria e pega o primeiro canal da lista
    const tab = await goTo(`https://www.twitch.tv/directory/category/${GAME_SLUG}?sort=VIEWER_COUNT`);
    const login = await firstChannelInDirectory(tab.id);
    if (!login) { tell("nenhuma live de Medivia Online no ar agora"); badge("0", "#777"); return; }
    logins = [login];
  }

  // não abre de novo um canal que acabou de abrir e caiu (tenta o próximo)
  const { recent = {} } = await chrome.storage.local.get("recent");
  const now = Date.now();
  for (const k of Object.keys(recent)) if (now - recent[k] > 30 * 60_000) delete recent[k];
  const login = logins.find(l => !recent[l]) || logins[0];
  recent[login] = now;
  await chrome.storage.local.set({ recent, lastLogin: login });

  const tab = await goTo(`https://www.twitch.tv/${login}?cebolao`); // ?cebolao: leve.js deixa essa aba em 160p (o chat fica na tela)
  tell(`abri a live de ${login} (Medivia Online) numa janelinha do Chrome`);
  await startAndHide(tab);
}

// ------------------------------------------------------------------ Twitch (GQL)
async function gql(query) {
  const r = await fetch("https://gql.twitch.tv/gql", {
    method: "POST",
    signal: AbortSignal.timeout(15000),
    headers: { "Client-Id": CLIENT_ID, "Content-Type": "application/json" },
    body: JSON.stringify({ query }),
  });
  const j = await r.json();
  if (!r.ok || j.errors) throw new Error(JSON.stringify(j.errors || r.status));
  return j.data;
}

/** login → true se está no ar em Medivia Online. */
async function gqlChannels(logins) {
  const uniq = [...new Set(logins)].slice(0, 30);
  const q = "query {" + uniq.map((l, i) => ` u${i}: user(login: "${l}") { login stream { id game { name } } }`).join("") + " }";
  const d = await gql(q);
  const out = {};
  uniq.forEach((l, i) => {
    const u = d["u" + i];
    out[l] = !!(u && u.stream && u.stream.game && u.stream.game.name === GAME);
  });
  return out;
}

/** Canais no ar na categoria, mais assistidos primeiro (drops = só os com drops ligados). */
async function gqlStreams(drops) {
  const opts = drops ? `, options: { sort: VIEWER_COUNT, systemFilters: [DROPS_ENABLED] }` : `, options: { sort: VIEWER_COUNT }`;
  const d = await gql(`query { game(name: "${GAME}") { streams(first: 30${opts}) { edges { node { broadcaster { login } } } } } }`);
  return (d.game?.streams?.edges ?? []).map(e => e.node?.broadcaster?.login).filter(Boolean);
}

// ------------------------------------------------------------------ plano B: lê a página
async function run(tabId, func) {
  try {
    const [r] = await chrome.scripting.executeScript({ target: { tabId }, func, args: [GAME] });
    return r?.result;
  } catch { return null; }
}

/** Na aba da extensão: se o vídeo parou (pausado), dá play de novo. */
function keepPlaying(tabId) {
  return run(tabId, () => { const v = document.querySelector("video"); if (v && v.paused) v.play().catch(() => {}); });
}

function pageSaysMediviaLive(tabId) {
  return run(tabId, game => {
    const link = document.querySelector('a[data-a-target="stream-game-link"]');
    const live = document.querySelector(".live-indicator-container, [data-a-target='animated-channel-viewers-count']");
    return !!(link && live && link.textContent.trim().toLowerCase() === game.toLowerCase());
  });
}

async function firstChannelInDirectory(tabId) {
  for (let i = 0; i < 20; i++) {
    await new Promise(r => setTimeout(r, 1500));
    const login = await run(tabId, () => {
      const a = document.querySelector('a[data-a-target="preview-card-image-link"], a[data-a-target="preview-card-channel-link"]');
      if (!a) return null;
      const first = new URL(a.href).pathname.split("/")[1];
      return first ? first.toLowerCase() : null;
    });
    if (login) return login;
  }
  return null;
}
