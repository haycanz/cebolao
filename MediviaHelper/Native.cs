using System.Runtime.InteropServices;
using System.Text;

namespace MediviaHelper;

internal static class Native
{
    // ---------- DWM thumbnails (mesma técnica do OnTopReplica) ----------
    public const int DWM_TNP_RECTDESTINATION = 0x1;
    public const int DWM_TNP_RECTSOURCE = 0x2;
    public const int DWM_TNP_OPACITY = 0x4;
    public const int DWM_TNP_VISIBLE = 0x8;
    public const int DWM_TNP_SOURCECLIENTAREAONLY = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct DWM_THUMBNAIL_PROPERTIES
    {
        public int dwFlags;
        public RECT rcDestination;
        public RECT rcSource;
        public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")]
    public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);

    [DllImport("dwmapi.dll")]
    public static extern int DwmUnregisterThumbnail(IntPtr thumb);

    [DllImport("dwmapi.dll")]
    public static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);

    // ---------- Janelas ----------
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hWnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);

    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, int flags);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const int SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    /// <summary>Não mexe na janela "dona" junto (sem isso, subir a barrinha subia o recorte do boneco também).</summary>
    public const int SWP_NOOWNERZORDER = 0x200;

    /// <summary>Põe a janela no topo das "sempre no topo", sem foco, sem mover e sem arrastar a dona junto.</summary>
    public static void BringToTopmost(IntPtr hWnd) =>
        SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

    public const int SW_RESTORE = 9;

    public const int WS_EX_TOOLWINDOW = 0x80;
    public const int WS_EX_TOPMOST = 0x8;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WM_NCHITTEST = 0x84;
    public const int WM_MOUSEACTIVATE = 0x21;
    public const int WM_LBUTTONDOWN = 0x201;
    public const int MK_CONTROL = 0x8;
    public const int MA_NOACTIVATE = 3;
    public const int WM_SIZING = 0x214;
    public const int WM_EXITSIZEMOVE = 0x232;
    public const int HTBOTTOMRIGHT = 17;

    public static string GetTitle(IntPtr hWnd)
    {
        int len = GetWindowTextLength(hWnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>
    /// Trava de segurança: só é janela do Medivia se for um cliente SDL ("SDL_app") COM "Medivia" no título.
    /// Outros jogos SDL (ex.: CS2) têm a mesma classe, então o título é obrigatório, mesmo com o filtro vazio.
    /// Só consulta a janela (classe e título), não abre o processo dono.
    /// </summary>
    public static bool IsMediviaWindow(IntPtr hWnd) =>
        IsWindow(hWnd) && GetClass(hWnd) == "SDL_app" &&
        GetTitle(hWnd).Contains("Medivia", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nome da classe da janela (só consulta a janela, não abre o processo dono).</summary>
    public static string GetClass(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Retângulo da área cliente da janela, em coordenadas de tela (pixels físicos).</summary>
    public static Rectangle GetClientScreenRect(IntPtr hWnd)
    {
        GetClientRect(hWnd, out var r);
        var p = new POINT();
        ClientToScreen(hWnd, ref p);
        return new Rectangle(p.X, p.Y, r.Width, r.Height);
    }

    // ---------- Captura da imagem da janela (só leitura, funciona com a janela atrás de outras) ----------
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    const uint PW_RENDERFULLCONTENT = 0x2;

    /// <summary>
    /// Imagem da área cliente da janela, mesmo que ela esteja atrás de outras janelas.
    /// Retorna null se a janela estiver minimizada (o Windows não desenha janelas minimizadas).
    /// </summary>
    public static Bitmap? CaptureClient(IntPtr hWnd)
    {
        if (!IsWindow(hWnd) || IsIconic(hWnd)) return null;
        if (!GetWindowRect(hWnd, out var wr) || wr.Width <= 0 || wr.Height <= 0) return null;
        var client = GetClientScreenRect(hWnd);
        if (client.Width <= 0 || client.Height <= 0) return null;

        using var full = new Bitmap(wr.Width, wr.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        bool ok;
        using (var g = Graphics.FromImage(full))
        {
            var hdc = g.GetHdc();
            try { ok = PrintWindow(hWnd, hdc, PW_RENDERFULLCONTENT); }
            finally { g.ReleaseHdc(hdc); }
        }
        if (!ok) return null;

        // recorta só a área cliente (sem borda/barra de título)
        var src = new Rectangle(client.X - wr.Left, client.Y - wr.Top, client.Width, client.Height);
        src.Intersect(new Rectangle(0, 0, full.Width, full.Height));
        if (src.Width <= 0 || src.Height <= 0) return null;
        return full.Clone(src, full.PixelFormat);
    }

    // ---------- Envio de tecla para uma janela (mensagem de teclado, sem foco) ----------
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101;

    static bool IsExtended(Keys k) => k is Keys.Insert or Keys.Delete or Keys.Home or Keys.End
        or Keys.PageUp or Keys.PageDown or Keys.Up or Keys.Down or Keys.Left or Keys.Right
        or Keys.Divide or Keys.NumLock;

    static IntPtr KeyLParam(Keys k, bool up)
    {
        uint scan = MapVirtualKey((uint)k, 0) & 0xFF;
        uint l = 1 | (scan << 16);
        if (IsExtended(k)) l |= 1u << 24;
        if (up) l |= (1u << 30) | (1u << 31);
        return (IntPtr)(int)l;
    }

    public static bool PostKeyDown(IntPtr hWnd, Keys k) => PostMessage(hWnd, WM_KEYDOWN, (IntPtr)(int)k, KeyLParam(k, false));
    public static bool PostKeyUp(IntPtr hWnd, Keys k) => PostMessage(hWnd, WM_KEYUP, (IntPtr)(int)k, KeyLParam(k, true));

    // Para atalhos (Ctrl+K, Ctrl+Q): SendMessage entrega a tecla direto para a janela, sem passar pelo
    // TranslateMessage do jogo. Com PostMessage o Ctrl não fica "apertado de verdade", então o TranslateMessage
    // gerava um WM_CHAR 'k' a mais, que o jogo escrevia no campo de texto (ex.: no texto da hotkey do Ctrl+K).
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    const uint SMTO_ABORTIFHUNG = 0x2;
    public static bool SendKeyDown(IntPtr hWnd, Keys k) => SendMessageTimeout(hWnd, WM_KEYDOWN, (IntPtr)(int)k, KeyLParam(k, false), SMTO_ABORTIFHUNG, 1000, out _) != IntPtr.Zero;
    public static bool SendKeyUp(IntPtr hWnd, Keys k) => SendMessageTimeout(hWnd, WM_KEYUP, (IntPtr)(int)k, KeyLParam(k, true), SMTO_ABORTIFHUNG, 1000, out _) != IntPtr.Zero;

    const int WM_CHAR = 0x102;
    /// <summary>Digita um caractere num campo de texto do jogo (só o texto, sem apertar a tecla).</summary>
    public static bool PostChar(IntPtr hWnd, char c) => PostMessage(hWnd, WM_CHAR, (IntPtr)c, (IntPtr)1);

    // ---------- Clique do mouse numa janela (mensagem de mouse, sem mexer no cursor real) ----------
    const int WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
    public const int MK_LBUTTON = 0x1, MK_RBUTTON = 0x2;

    static IntPtr PointLParam(int x, int y) => (IntPtr)((y << 16) | (x & 0xFFFF));

    /// <summary>Move o "mouse" da janela para (x, y) da área cliente.</summary>
    public static bool PostMouseMove(IntPtr hWnd, int x, int y, int buttons) => PostMessage(hWnd, WM_MOUSEMOVE, (IntPtr)buttons, PointLParam(x, y));

    public static bool PostMouseDown(IntPtr hWnd, bool right, int x, int y) =>
        PostMessage(hWnd, right ? WM_RBUTTONDOWN : WM_LBUTTONDOWN, (IntPtr)(right ? MK_RBUTTON : MK_LBUTTON), PointLParam(x, y));

    public static bool PostMouseUp(IntPtr hWnd, bool right, int x, int y) =>
        PostMessage(hWnd, right ? WM_RBUTTONUP : WM_LBUTTONUP, IntPtr.Zero, PointLParam(x, y));

    /// <summary>Gira a rodinha do "mouse" em (x, y) da área cliente: <paramref name="notches"/> negativo = para baixo.</summary>
    public static void PostMouseWheel(IntPtr hWnd, int x, int y, int notches)
    {
        const int WM_MOUSEWHEEL = 0x20A;
        PostMouseMove(hWnd, x, y, 0);
        var p = new POINT { X = x, Y = y };
        ClientToScreen(hWnd, ref p); // a rodinha leva a posição na tela, não na janela
        PostMessage(hWnd, WM_MOUSEWHEEL, (IntPtr)((notches * 120) << 16), PointLParam(p.X, p.Y));
    }

    /// <summary>
    /// Arrasta com o botão esquerdo de <paramref name="a"/> até <paramref name="b"/> (sem tecla nenhuma).
    /// Tudo vai junto, sem pausa, pelo mesmo motivo do clique (SDL).
    /// </summary>
    public static void PostDrag(IntPtr hWnd, Point a, Point b)
    {
        PostMouseMove(hWnd, a.X, a.Y, 0);
        PostMouseDown(hWnd, false, a.X, a.Y);
        const int steps = 6;
        for (int i = 1; i <= steps; i++)
            PostMouseMove(hWnd, a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps, MK_LBUTTON);
        PostMouseUp(hWnd, false, b.X, b.Y);
        PostMouseMove(hWnd, b.X, b.Y, 0);
    }

    // ---------- Atalho global (liga/desliga a automação) ----------
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    public const int WM_HOTKEY = 0x312;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    const uint GW_HWNDPREV = 3;

    /// <summary>Posição da janela na pilha de janelas (0 = a mais na frente). Menor = usada mais recentemente.</summary>
    public static int ZOrder(IntPtr hWnd)
    {
        int n = 0;
        for (var h = GetWindow(hWnd, GW_HWNDPREV); h != IntPtr.Zero && n < 100000; h = GetWindow(h, GW_HWNDPREV)) n++;
        return n;
    }

    /// <summary>Traz a janela para frente (restaura se estiver minimizada).</summary>
    public static void Activate(IntPtr hWnd)
    {
        if (!IsWindow(hWnd)) return;
        if (IsIconic(hWnd)) ShowWindow(hWnd, SW_RESTORE);
        // Sem simular teclas: o clique do usuário no nosso botão já autoriza a troca de foco.
        SetForegroundWindow(hWnd);
        BringWindowToTop(hWnd);
    }
}
