// Cebolão Twitch Drops: deixa leve só a live que a extensão abriu (endereço com ?cebolao), para o Chrome não travar.
// - menor qualidade que a live tiver (160p quando existe): o drop conta igual em qualquer qualidade;
// - chat escondido: é a parte que mais pesa na página da Twitch.
// Roda no "mundo" da página (world MAIN) para conseguir mexer no player da Twitch direto.
// As suas lives (abas sem ?cebolao) não são tocadas: a qualidade que você usa volta logo depois que o player carrega.
(() => {
  try {
    const mine = new URLSearchParams(location.search).has("cebolao") || sessionStorage.getItem("cebolao") === "1";
    if (!mine) return;
    sessionStorage.setItem("cebolao", "1"); // continua leve se a aba recarregar ou mudar de canal

    // 1) antes do player carregar: pede 160p pelo jeito que a Twitch guarda a escolha.
    //    Essa escolha vale para todas as abas da Twitch, então a sua é devolvida sempre que aparecer 160p lá.
    //    Um 160p que já estava guardado é tratado como sobra da extensão (a 1.8.2 deixava) e vira o padrão da Twitch.
    const KEY = "video-quality";
    const low = v => typeof v === "string" && /"default":"160p/.test(v);
    let old = sessionStorage.getItem("cebolaoOld"); // a aba recarregou: usa o que foi guardado na primeira vez
    if (old === null) {
      old = localStorage.getItem(KEY);
      if (low(old)) old = null;
      sessionStorage.setItem("cebolaoOld", old === null ? "" : old);
    } else if (old === "") old = null;
    localStorage.setItem(KEY, JSON.stringify({ default: "160p30" }));
    const giveBack = () => {
      try {
        if (!low(localStorage.getItem(KEY))) return;
        if (old === null) localStorage.removeItem(KEY); else localStorage.setItem(KEY, old);
      } catch { }
    };
    setTimeout(() => { giveBack(); setInterval(giveBack, 3000); }, 15000);
    addEventListener("pagehide", giveBack);

    // 2) chat escondido (o estilo é posto de novo se a página o tirar; no comecinho ela ainda nem tem onde pôr)
    const css = document.createElement("style");
    css.textContent = `
      .channel-root__right-column, .right-column, .chat-shell, .stream-chat,
      [data-a-target="right-column-chat-bar"], [data-test-selector="chat-scrollable-area__message-container"] { display: none !important; }`;
    const hideChat = () => {
      const where = document.head || document.documentElement;
      if (where && !css.isConnected) where.appendChild(css);
    };
    hideChat();
    document.addEventListener("DOMContentLoaded", hideChat);

    // 3) o pedido acima nem sempre vale (a Twitch às vezes volta para "Automático", ou recarrega o player depois de
    //    um anúncio), então confere o player de tempos em tempos e escolhe a menor qualidade que ele oferece.
    const fiberOf = el => {
      for (const k in el) if (k.startsWith("__reactFiber$") || k.startsWith("__reactInternalInstance$")) return el[k];
      return null;
    };
    const findPlayer = () => {
      const els = [document.querySelector("video"), document.querySelector('[data-a-target="video-player"]'), document.querySelector(".video-player")];
      for (const el of els) {
        // o <video> é criado pelo player (não pelo React): sobe até o primeiro elemento que o React conhece
        let e = el, f = null;
        while (e && !(f = fiberOf(e))) e = e.parentElement;
        for (let i = 0; f && i < 150; i++, f = f.return) {
          const p = f.memoizedProps && f.memoizedProps.mediaPlayerInstance;
          if (p) {
            if (typeof p.setQuality === "function") return p;
            if (p.core && typeof p.core.setQuality === "function") return p.core;
          }
        }
      }
      return null;
    };
    const dbg = window.__cebolao = { ticks: 0, err: null };
    const fixQuality = () => {
      dbg.ticks++;
      hideChat();
      try {
        const p = findPlayer();
        if (!p) return;
        const qs = (p.getQualities && p.getQualities()) || [];
        if (!qs.length) return;
        const lowest = qs.reduce((a, b) => ((b.height || 9999) < (a.height || 9999) ? b : a));
        const cur = p.getQuality && p.getQuality();
        const auto = p.isAutoQualityMode && p.isAutoQualityMode();
        if (auto || !cur || cur.name !== lowest.name) {
          if (p.setAutoQualityMode) p.setAutoQualityMode(false);
          p.setQuality(lowest);
        }
      } catch (e) { dbg.err = String(e); }
    };
    setInterval(fixQuality, 3000);
  } catch { }
})();
