// Cebolão Twitch Drops: deixa leve só a live que a extensão abriu (endereço com ?cebolao), para o Chrome não travar.
// - qualidade 160p: o drop conta igual em qualquer qualidade;
// - chat escondido: é a parte que mais pesa na página da Twitch.
// A qualidade que você usa nas suas lives é guardada e volta logo depois que o player da extensão carrega.
(() => {
  try {
    const mine = new URLSearchParams(location.search).has("cebolao") || sessionStorage.getItem("cebolao") === "1";
    if (!mine) return;
    sessionStorage.setItem("cebolao", "1"); // continua leve se a aba recarregar ou mudar de canal

    const KEY = "video-quality";
    const old = localStorage.getItem(KEY);
    localStorage.setItem(KEY, JSON.stringify({ default: "160p30" }));
    setTimeout(() => {
      try { if (old === null) localStorage.removeItem(KEY); else localStorage.setItem(KEY, old); } catch { }
    }, 20000);

    const css = document.createElement("style");
    css.textContent = `
      .channel-root__right-column, .right-column, .chat-shell, .stream-chat,
      [data-a-target="right-column-chat-bar"], [data-test-selector="chat-scrollable-area__message-container"] { display: none !important; }`;
    (document.head || document.documentElement).appendChild(css);
  } catch { }
})();
