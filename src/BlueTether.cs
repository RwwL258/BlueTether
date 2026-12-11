using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

class BlueTether {
    const string MutexName = "Local\\BlueTether_Singleton_v1";
    const string StopEventName = "Local\\BlueTether_Stop_v1";

    class Config {
        public string Device = "";
        public string Adapter = "";
        public bool RfcommTrigger = true;
        public int AutomateDelaySec = 3;
        public int RetryDelaySec = 3;
        public bool SkipWhenUsbTether = true;
        public bool ClashVergeSync = false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MENUITEMINFO {
        public uint cbSize, fMask, fType, fState, wID;
        public IntPtr hSubMenu, hbmpChecked, hbmpUnchecked, dwItemData, dwTypeData;
        public uint cch;
        public IntPtr hbmpItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CMINVOKECOMMANDINFO {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd, lpVerb, lpParameters, lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
    }

    [StructLayout(LayoutKind.Explicit, Size = 264)]
    struct STRRET { [FieldOffset(0)] public uint uType; [FieldOffset(4)] public IntPtr pOleStr; }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder {
        void ParseDisplayName(IntPtr h, IntPtr p, [MarshalAs(UnmanagedType.LPWStr)] string n, out uint e, out IntPtr id, ref uint a);
        void EnumObjects(IntPtr h, uint f, out IEnumIDList e);
        void BindToObject(IntPtr id, IntPtr p, ref Guid r, out IntPtr v);
        void BindToStorage(IntPtr id, IntPtr p, ref Guid r, out IntPtr v);
        [PreserveSig] int CompareIDs(IntPtr l, IntPtr a, IntPtr b);
        void CreateViewObject(IntPtr h, ref Guid r, out IntPtr v);
        void GetAttributesOf(uint c, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] a, ref uint f);
        void GetUIObjectOf(IntPtr h, uint c, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] a, ref Guid r, IntPtr res, out IntPtr v);
        void GetDisplayNameOf(IntPtr id, uint f, out STRRET n);
        void SetNameOf(IntPtr h, IntPtr id, [MarshalAs(UnmanagedType.LPWStr)] string n, uint f, out IntPtr o);
    }

    [ComImport, Guid("000214F2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumIDList {
        [PreserveSig] int Next(uint c, out IntPtr e, out uint f);
        [PreserveSig] int Skip(uint c);
        [PreserveSig] int Reset();
        void Clone(out IEnumIDList e);
    }

    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu {
        [PreserveSig] int QueryContextMenu(IntPtr m, uint idx, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO ici);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr res, StringBuilder name, uint max);
    }

    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2 {
        [PreserveSig] int QueryContextMenu(IntPtr m, uint idx, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO ici);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr res, StringBuilder name, uint max);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wp, IntPtr lp);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string n, IntPtr p, out IntPtr id, uint sIn, out uint sOut);
    [DllImport("shell32.dll")] static extern int SHBindToObject(IShellFolder sf, IntPtr id, IntPtr p, ref Guid r, out IShellFolder v);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrRetToBufW(ref STRRET s, IntPtr id, StringBuilder b, uint c);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMenuItemInfo(IntPtr m, uint i, bool byPos, ref MENUITEMINFO info);
    [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr pv);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    delegate bool EnumWinProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWinProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)] struct BLUETOOTH_FIND_RADIO_PARAMS { public uint dwSize; }
    [StructLayout(LayoutKind.Sequential)] struct SYSTEMTIME { public ushort y, m, dow, d, h, min, s, ms; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BLUETOOTH_DEVICE_INFO {
        public uint dwSize;
        public ulong Address;
        public uint ulClassofDevice;
        [MarshalAs(UnmanagedType.Bool)] public bool fConnected, fRemembered, fAuthenticated;
        public SYSTEMTIME stLastSeen, stLastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct BLUETOOTH_DEVICE_SEARCH_PARAMS {
        public uint dwSize;
        [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated, fReturnRemembered, fReturnUnknown, fReturnConnected, fIssueInquiry;
        public byte cTimeoutMultiplier;
        public IntPtr hRadio;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct SOCKADDR_BTH {
        public ushort addressFamily;
        public ulong btAddr;
        public Guid serviceClassId;
        public uint port;
    }
    [StructLayout(LayoutKind.Sequential)] struct WSADATA { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 408)] public byte[] data; }
    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS p, out IntPtr hRadio);
    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern bool BluetoothFindRadioClose(IntPtr hFind);
    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS p, ref BLUETOOTH_DEVICE_INFO info);
    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO info);
    [DllImport("BluetoothAPIs.dll", SetLastError = true)]
    static extern bool BluetoothFindDeviceClose(IntPtr hFind);
    [DllImport("ws2_32.dll")] static extern int WSAStartup(ushort ver, out WSADATA data);
    [DllImport("ws2_32.dll")] static extern IntPtr socket(int af, int type, int proto);
    [DllImport("ws2_32.dll")] static extern int connect(IntPtr s, ref SOCKADDR_BTH addr, int namelen);
    [DllImport("ws2_32.dll")] static extern int closesocket(IntPtr s);
    [DllImport("ws2_32.dll")] static extern int WSAGetLastError();
    static bool wsaInited = false;

    static bool IsBluetoothRadioReady() {
        try {
            var p = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_FIND_RADIO_PARAMS)) };
            IntPtr hRadio;
            IntPtr hFind = BluetoothFindFirstRadio(ref p, out hRadio);
            if (hFind != IntPtr.Zero) {
                if (hRadio != IntPtr.Zero) CloseHandle(hRadio);
                BluetoothFindRadioClose(hFind);
                return true;
            }
        } catch { return true; }
        return false;
    }

    static bool FindBluetoothDevice(string deviceMatch, out ulong btAddr, out bool isConnected) {
        btAddr = 0; isConnected = false;
        if (string.IsNullOrEmpty(deviceMatch)) return false;
        try {
            var sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS {
                dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS)),
                fReturnAuthenticated = true, fReturnRemembered = true, fReturnConnected = true
            };
            var info = new BLUETOOTH_DEVICE_INFO { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO)) };
            IntPtr hFind = BluetoothFindFirstDevice(ref sp, ref info);
            if (hFind == IntPtr.Zero) return false;
            try {
                do {
                    if (info.szName != null && info.szName.IndexOf(deviceMatch, StringComparison.OrdinalIgnoreCase) >= 0) {
                        btAddr = info.Address;
                        isConnected = info.fConnected;
                        return true;
                    }
                } while (BluetoothFindNextDevice(hFind, ref info));
            } finally { BluetoothFindDeviceClose(hFind); }
        } catch { }
        return false;
    }

    static bool OpenPhoneBluetoothSocket(ulong btAddr, out IntPtr sockOut, out string detail) {
        sockOut = IntPtr.Zero;
        detail = "skipped";
        if (btAddr == 0) return true;
        try {
            if (!wsaInited) { WSADATA wd; WSAStartup(0x0202, out wd); wsaInited = true; }
            IntPtr sock = socket(32, 1, 3); // AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM
            if (sock == IntPtr.Zero || sock == (IntPtr)(-1)) { detail = "socket_err_" + WSAGetLastError(); return true; }
            var sa = new SOCKADDR_BTH {
                addressFamily = 32,
                btAddr = btAddr,
                serviceClassId = new Guid("00001112-0000-1000-8000-00805F9B34FB"), // Headset Audio Gateway (triggers Android BT connected)
                port = 0
            };
            int rc = connect(sock, ref sa, Marshal.SizeOf(typeof(SOCKADDR_BTH)));
            if (rc == 0) {
                sockOut = sock;
                detail = "rfcomm_connected";
                return true;
            }
            int err = WSAGetLastError();
            closesocket(sock);
            if (err == 10061 || err == 10013) { detail = "acl_triggered_" + err; return true; }
            detail = "unreachable_" + err;
            return false;
        } catch (Exception ex) { detail = "trigger_err_" + ex.Message; return true; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREATESTRUCT {
        public IntPtr lpCreateParams, hInstance, hMenu, hwndParent;
        public int cy, cx, y, x, style;
        public IntPtr lpszName, lpszClass;
        public uint dwExStyle;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct CBT_CREATEWND { public IntPtr lpcs, hwndInsertAfter; }

    static bool IsDialogWindow(IntPtr hWnd) {
        var sb = new StringBuilder(32);
        return GetClassName(hWnd, sb, 32) > 0 && sb.ToString() == "#32770";
    }

    static int InvokeSilent(IContextMenu cm, ref CMINVOKECOMMANDINFO ici, out bool dialogSuppressed) {
        bool suppressed = false;
        uint myPid = GetCurrentProcessId();
        IntPtr hook = IntPtr.Zero;
        HookProc proc = (code, wp, lp) => {
            if ((code == 3 || code == 5) && IsDialogWindow(wp)) {
                if (code == 3 && lp != IntPtr.Zero) {
                    var cbt = (CBT_CREATEWND)Marshal.PtrToStructure(lp, typeof(CBT_CREATEWND));
                    if (cbt.lpcs != IntPtr.Zero) {
                        var cs = (CREATESTRUCT)Marshal.PtrToStructure(cbt.lpcs, typeof(CREATESTRUCT));
                        cs.style &= ~0x10000000; // strip WS_VISIBLE
                        cs.x = -32000; cs.y = -32000;
                        Marshal.StructureToPtr(cs, cbt.lpcs, false);
                    }
                }
                ShowWindow(wp, 0);
                if (code == 5) return (IntPtr)1;
            }
            return CallNextHookEx(hook, code, wp, lp);
        };
        hook = SetWindowsHookEx(5, proc, IntPtr.Zero, GetCurrentThreadId());
        using (var sweeper = new Timer(_ => {
            EnumWindows((h, l) => {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pid == myPid && IsDialogWindow(h)) {
                    ShowWindow(h, 0);
                    if (GetDlgItem(h, 1) != IntPtr.Zero) { // IDOK button -> error/alert dialog
                        suppressed = true;
                        PostMessage(h, 0x0111, (IntPtr)1, IntPtr.Zero);
                        PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    }
                }
                return true;
            }, IntPtr.Zero);
        }, null, 200, 200)) {
            try {
                return cm.InvokeCommand(ref ici);
            } finally {
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                GC.KeepAlive(proc);
                dialogSuppressed = suppressed;
            }
        }
    }

    static string DetectPanAdapterName() {
        try {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if (nic.Description.IndexOf("Personal Area Network", StringComparison.OrdinalIgnoreCase) >= 0)
                    return nic.Name;
            }
        } catch { }
        return "";
    }

    static bool IsAdapterUp(string adapterName) {
        try {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if ((!string.IsNullOrEmpty(adapterName) && string.Equals(nic.Name, adapterName, StringComparison.OrdinalIgnoreCase)) ||
                    nic.Description.IndexOf("Personal Area Network", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }
        } catch { }
        return false;
    }

    static uint FindAccessPointId(IntPtr hMenu, IContextMenu cm, IContextMenu2 cm2, out bool alreadyConnected) {
        alreadyConnected = false;
        int count = GetMenuItemCount(hMenu);
        for (uint i = 0; i < count; i++) {
            var mii = new MENUITEMINFO { cbSize = (uint)Marshal.SizeOf(typeof(MENUITEMINFO)), fMask = 0x47 };
            IntPtr buf = Marshal.AllocHGlobal(512);
            mii.dwTypeData = buf; mii.cch = 255;
            try {
                if (!GetMenuItemInfo(hMenu, i, true, ref mii)) continue;
                string text = Marshal.PtrToStringUni(buf) ?? "";
                if (mii.hSubMenu != IntPtr.Zero) {
                    if (cm2 != null) cm2.HandleMenuMsg(0x0117, mii.hSubMenu, (IntPtr)i);
                    bool subConn;
                    uint subId = FindAccessPointId(mii.hSubMenu, cm, cm2, out subConn);
                    if (subConn) { alreadyConnected = true; return 0; }
                    if (subId > 0) return subId;
                } else if (mii.wID >= 1 && mii.wID < 0x7FFF) {
                    if (text.IndexOf("Disconnect", StringComparison.OrdinalIgnoreCase) >= 0 || text.Contains("断开")) {
                        alreadyConnected = true;
                        return 0;
                    }
                    if (text.IndexOf("Access point", StringComparison.OrdinalIgnoreCase) >= 0 || text.Contains("接入点")) {
                        return mii.wID;
                    }
                }
            } finally { Marshal.FreeHGlobal(buf); }
        }
        return 0;
    }

    static string TryConnectAccessPoint(string deviceMatch) {
        IntPtr pidlFolder = IntPtr.Zero;
        IShellFolder sf = null;
        IEnumIDList enumList = null;
        try {
            uint attr;
            if (SHParseDisplayName("shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}", IntPtr.Zero, out pidlFolder, 0, out attr) != 0)
                return "parse_failed";
            Guid iidSF = new Guid("000214E6-0000-0000-C000-000000000046");
            if (SHBindToObject(null, pidlFolder, IntPtr.Zero, ref iidSF, out sf) != 0 || sf == null)
                return "bind_failed";
            sf.EnumObjects(IntPtr.Zero, 0x60, out enumList);
            if (enumList == null) return "enum_failed";

            IntPtr pidlItem; uint fetched;
            while (enumList.Next(1, out pidlItem, out fetched) == 0 && fetched == 1) {
                try {
                    STRRET sr; sf.GetDisplayNameOf(pidlItem, 0, out sr);
                    var sb = new StringBuilder(260);
                    StrRetToBufW(ref sr, pidlItem, sb, 260);
                    if (sb.ToString().IndexOf(deviceMatch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Guid iidCM = new Guid("000214e4-0000-0000-c000-000000000046");
                    IntPtr pCm = IntPtr.Zero;
                    IContextMenu cm = null;
                    IntPtr hMenu = IntPtr.Zero;
                    try {
                        sf.GetUIObjectOf(IntPtr.Zero, 1, new IntPtr[] { pidlItem }, ref iidCM, IntPtr.Zero, out pCm);
                        if (pCm == IntPtr.Zero) return "no_context_menu";
                        cm = (IContextMenu)Marshal.GetObjectForIUnknown(pCm);
                        hMenu = CreatePopupMenu();
                        cm.QueryContextMenu(hMenu, 0, 1, 0x7FFF, 0);
                        bool alreadyConn;
                        uint id = FindAccessPointId(hMenu, cm, cm as IContextMenu2, out alreadyConn);
                        if (alreadyConn) return "already_connected";
                        if (id == 0) return "no_access_point_menu";
                        var ici = new CMINVOKECOMMANDINFO {
                            cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFO)),
                            fMask = 0x00000400, // CMIC_MASK_FLAG_NO_UI
                            lpVerb = (IntPtr)(id - 1),
                            nShow = 0
                        };
                        bool dialogSuppressed;
                        int hr = InvokeSilent(cm, ref ici, out dialogSuppressed);
                        if (dialogSuppressed) return "failed_dialog_suppressed";
                        return hr == 0 ? "invoked" : string.Format("invoke_hr_0x{0:X8}", hr);
                    } finally {
                        if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
                        if (cm != null) Marshal.ReleaseComObject(cm);
                        if (pCm != IntPtr.Zero) Marshal.Release(pCm);
                    }
                } finally { CoTaskMemFree(pidlItem); }
            }
            return "device_not_found";
        } catch (Exception ex) {
            return "error:" + ex.Message;
        } finally {
            if (enumList != null) Marshal.ReleaseComObject(enumList);
            if (sf != null) Marshal.ReleaseComObject(sf);
            if (pidlFolder != IntPtr.Zero) CoTaskMemFree(pidlFolder);
        }
    }

    static string LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bluetether.log");

    static void Log(string msg) {
        try {
            var fi = new FileInfo(LogPath);
            if (fi.Exists && fi.Length > 65536) File.WriteAllText(LogPath, "");
            File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + msg + Environment.NewLine, Encoding.UTF8);
        } catch { }
    }

    static string FindUsbTetherAdapter() {
        try {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.Description.IndexOf("Remote NDIS", StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses) {
                    if (ua.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                        !ua.Address.ToString().StartsWith("169.254."))
                        return nic.Name;
                }
            }
        } catch { }
        return null;
    }

    static bool ReplaceFileRegex(string path, string pattern, string replacement) {
        if (!File.Exists(path)) return false;
        string txt = File.ReadAllText(path, Encoding.UTF8);
        string next = Regex.Replace(txt, pattern, replacement, RegexOptions.Multiline);
        if (next == txt) return false;
        File.WriteAllText(path, next, new UTF8Encoding(false));
        return true;
    }

    static bool SyncClashVergeIface(string targetIface) {
        if (string.IsNullOrEmpty(targetIface)) return true;
        try {
            string cvDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "io.github.clash-verge-rev.clash-verge-rev");
            string scriptPath = Path.Combine(cvDir, "profiles", "Script.js");
            string mergePath = Path.Combine(cvDir, "profiles", "Merge.yaml");
            string runtimePath = Path.Combine(cvDir, "clash-verge.yaml");
            if (!File.Exists(runtimePath)) return true;

            bool c1 = ReplaceFileRegex(scriptPath, @"const\s+PROXY_IFACE\s*=\s*'[^']*';", "const PROXY_IFACE = '" + targetIface + "';");
            bool c2 = ReplaceFileRegex(mergePath, @"^(\s+interface-name:\s*)[^\r\n]*", "${1}" + targetIface);
            bool c3 = ReplaceFileRegex(runtimePath, @"^(\s+interface-name:\s*)[^\r\n]*", "${1}" + targetIface);
            if (!c1 && !c2 && !c3) return true;

            string secret = "";
            var m = Regex.Match(File.ReadAllText(runtimePath, Encoding.UTF8), @"^secret:\s*(.+)$", RegexOptions.Multiline);
            if (m.Success) secret = m.Groups[1].Value.Trim().Trim('\'', '"');

            string pipeName = null;
            foreach (var f in Directory.GetFiles(@"\\.\pipe\")) {
                if (f.IndexOf("verge-mihomo-", StringComparison.OrdinalIgnoreCase) >= 0) { pipeName = f.Substring(9); break; }
            }
            if (pipeName == null) { Log("ClashVerge iface updated to [" + targetIface + "] (pipe inactive)."); return true; }

            string yaml = File.ReadAllText(runtimePath, Encoding.UTF8);
            var jb = new StringBuilder(yaml.Length + 64);
            jb.Append("{\"path\":\"\",\"payload\":\"");
            foreach (char ch in yaml) {
                if (ch == '\\') jb.Append("\\\\");
                else if (ch == '"') jb.Append("\\\"");
                else if (ch == '\r') jb.Append("\\r");
                else if (ch == '\n') jb.Append("\\n");
                else if (ch == '\t') jb.Append("\\t");
                else if (ch < 0x20) jb.AppendFormat("\\u{0:X4}", (int)ch);
                else jb.Append(ch);
            }
            jb.Append("\"}");
            byte[] bodyBytes = Encoding.UTF8.GetBytes(jb.ToString());
            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut)) {
                pipe.Connect(3000);
                string auth = string.IsNullOrEmpty(secret) ? "" : ("Authorization: Bearer " + secret + "\r\n");
                string req = "PUT /configs?force=true HTTP/1.1\r\nHost: localhost\r\n" + auth +
                    "Content-Type: application/json\r\nContent-Length: " + bodyBytes.Length + "\r\nConnection: close\r\n\r\n";
                byte[] headBytes = Encoding.ASCII.GetBytes(req);
                pipe.Write(headBytes, 0, headBytes.Length);
                pipe.Write(bodyBytes, 0, bodyBytes.Length);
                pipe.Flush();
                using (var sr = new StreamReader(pipe, Encoding.UTF8)) {
                    string firstLine = sr.ReadLine() ?? "";
                    Log("ClashVerge iface switched to [" + targetIface + "]: " + firstLine);
                    return firstLine.Contains("204") || firstLine.Contains("200");
                }
            }
        } catch (Exception ex) { Log("SyncClashVergeIface(" + targetIface + ") error: " + ex.Message); return false; }
    }

    static bool ParseBool(string v, bool defVal) {
        if (string.IsNullOrEmpty(v)) return defVal;
        v = v.Trim().ToLowerInvariant();
        if (v == "1" || v == "true" || v == "yes" || v == "on") return true;
        if (v == "0" || v == "false" || v == "no" || v == "off") return false;
        return defVal;
    }

    static Config LoadConfig(string[] args) {
        var cfg = new Config();
        string cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");
        if (File.Exists(cfgPath)) {
            try {
                foreach (var raw in File.ReadAllLines(cfgPath, Encoding.UTF8)) {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim().Trim('"');
                    int iv;
                    if (k == "device") cfg.Device = v;
                    else if (k == "adapter") cfg.Adapter = v;
                    else if (k == "rfcomm_trigger") cfg.RfcommTrigger = ParseBool(v, true);
                    else if (k == "automate_delay_sec" && int.TryParse(v, out iv) && iv >= 0 && iv <= 30) cfg.AutomateDelaySec = iv;
                    else if (k == "retry_delay_sec" && int.TryParse(v, out iv) && iv >= 0 && iv <= 30) cfg.RetryDelaySec = iv;
                    else if (k == "skip_when_usb_tether") cfg.SkipWhenUsbTether = ParseBool(v, true);
                    else if (k == "clash_verge_sync") cfg.ClashVergeSync = ParseBool(v, false);
                }
            } catch { }
        }
        foreach (var a in args) {
            int iv;
            if (a.StartsWith("--device=")) cfg.Device = a.Substring(9);
            else if (a.StartsWith("--adapter=")) cfg.Adapter = a.Substring(10);
            else if (a.StartsWith("--automate-delay=") && int.TryParse(a.Substring(17), out iv) && iv >= 0 && iv <= 30) cfg.AutomateDelaySec = iv;
            else if (a.StartsWith("--rfcomm-trigger=")) cfg.RfcommTrigger = ParseBool(a.Substring(17), true);
            else if (a.StartsWith("--skip-usb=")) cfg.SkipWhenUsbTether = ParseBool(a.Substring(11), true);
            else if (a.StartsWith("--clash-sync=")) cfg.ClashVergeSync = ParseBool(a.Substring(13), false);
        }
        if (string.IsNullOrEmpty(cfg.Adapter)) cfg.Adapter = DetectPanAdapterName();
        return cfg;
    }

    static bool ConnectWithAutomateTrigger(Config cfg, EventWaitHandle stopEvent, out string summary) {
        ulong btAddr; bool btConn;
        string prefix = "";
        IntPtr rfcommSock = IntPtr.Zero;
        try {
            if (cfg.RfcommTrigger && FindBluetoothDevice(cfg.Device, out btAddr, out btConn)) {
                string trig;
                bool reached = OpenPhoneBluetoothSocket(btAddr, out rfcommSock, out trig);
                prefix = "bt(" + (btConn ? "1" : "0") + "):" + trig + " -> ";
                if (!reached) { summary = "bt(" + (btConn ? "1" : "0") + "):" + trig; return false; }
                if (cfg.AutomateDelaySec > 0) {
                    if (stopEvent != null ? stopEvent.WaitOne(cfg.AutomateDelaySec * 1000) : false) { summary = "stopped"; return false; }
                    if (stopEvent == null) Thread.Sleep(cfg.AutomateDelaySec * 1000);
                }
                if (IsAdapterUp(cfg.Adapter)) { summary = prefix + "up"; return true; }
            }
            string res = TryConnectAccessPoint(cfg.Device);
            if (!IsAdapterUp(cfg.Adapter) && cfg.RetryDelaySec > 0) {
                if (stopEvent != null ? stopEvent.WaitOne(cfg.RetryDelaySec * 1000) : false) { summary = "stopped"; return false; }
                if (stopEvent == null) Thread.Sleep(cfg.RetryDelaySec * 1000);
                if (!IsAdapterUp(cfg.Adapter)) res = res + " / retry:" + TryConnectAccessPoint(cfg.Device);
            }
            summary = prefix + res;
            return IsAdapterUp(cfg.Adapter) || res.IndexOf("invoked", StringComparison.OrdinalIgnoreCase) >= 0 || res.IndexOf("already_connected", StringComparison.OrdinalIgnoreCase) >= 0;
        } finally { if (rfcommSock != IntPtr.Zero) closesocket(rfcommSock); }
    }

    [STAThread]
    static int Main(string[] args) {
        bool once = false, stop = false;
        foreach (var a in args) {
            if (a == "--once") once = true;
            else if (a == "--stop") stop = true;
        }
        if (stop) {
            try {
                using (var ev = EventWaitHandle.OpenExisting(StopEventName)) { ev.Set(); }
                Log("Stop signal sent.");
            } catch { }
            return 0;
        }

        var cfg = LoadConfig(args);
        if (string.IsNullOrEmpty(cfg.Device)) {
            Log("Error: device name is empty. Set 'device=' in config.ini or pass --device=<Name>.");
            return 2;
        }

        if (once) {
            string usbOnce = cfg.SkipWhenUsbTether ? FindUsbTetherAdapter() : null;
            if (usbOnce != null) {
                if (cfg.ClashVergeSync) SyncClashVergeIface(usbOnce);
                Log("Once: USB tether active (" + usbOnce + ").");
                return 0;
            }
            if (cfg.ClashVergeSync) SyncClashVergeIface(cfg.Adapter);
            if (IsAdapterUp(cfg.Adapter)) { Log("Once: already up."); return 0; }
            string res;
            bool ok = ConnectWithAutomateTrigger(cfg, null, out res);
            Log("Once: " + res);
            return ok ? 0 : 1;
        }

        bool createdNew;
        using (var mutex = new Mutex(true, MutexName, out createdNew)) {
            if (!createdNew) return 0;
            using (var stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName))
            using (var wakeEvent = new AutoResetEvent(false)) {
                int resetBackoff = 0;
                NetworkChange.NetworkAvailabilityChanged += (s, e) => wakeEvent.Set();
                NetworkChange.NetworkAddressChanged += (s, e) => wakeEvent.Set();
                PowerModeChangedEventHandler onPower = (s, e) => {
                    if (e.Mode == PowerModes.Resume) { Interlocked.Exchange(ref resetBackoff, 1); wakeEvent.Set(); }
                };
                SystemEvents.PowerModeChanged += onPower;
                Log("Daemon started (device=" + cfg.Device + ", adapter=" + cfg.Adapter + ", rfcomm=" + cfg.RfcommTrigger + ").");
                try {
                    bool lastUp = IsAdapterUp(cfg.Adapter);
                    string lastProxyIface = null;
                    int failCount = 0, radioWait = 0;
                    DateTime nextTryUtc = DateTime.UtcNow;
                    WaitHandle[] handles = new WaitHandle[] { stopEvent, wakeEvent };

                    while (true) {
                        if (Interlocked.Exchange(ref resetBackoff, 0) != 0) {
                            failCount = 0; radioWait = 0;
                            nextTryUtc = DateTime.UtcNow.AddSeconds(3);
                        }
                        if (string.IsNullOrEmpty(cfg.Adapter)) cfg.Adapter = DetectPanAdapterName();
                        string usbIface = cfg.SkipWhenUsbTether ? FindUsbTetherAdapter() : null;
                        if (cfg.ClashVergeSync) {
                            string desiredIface = usbIface ?? cfg.Adapter;
                            if (!string.IsNullOrEmpty(desiredIface) && !string.Equals(desiredIface, lastProxyIface, StringComparison.OrdinalIgnoreCase)) {
                                if (SyncClashVergeIface(desiredIface)) lastProxyIface = desiredIface;
                            }
                        }
                        if (usbIface != null) {
                            lastUp = true; failCount = 0; radioWait = 0;
                            if (WaitHandle.WaitAny(handles, 30000) == 0) break;
                            continue;
                        }
                        bool up = IsAdapterUp(cfg.Adapter);
                        if (up) {
                            if (!lastUp) Log("Connected (" + cfg.Adapter + " is Up).");
                            lastUp = true; failCount = 0; radioWait = 0;
                            if (WaitHandle.WaitAny(handles, 30000) == 0) break;
                            continue;
                        }
                        if (lastUp) {
                            Log("Disconnected (" + cfg.Adapter + " is Down).");
                            lastUp = false; failCount = 0; radioWait = 0;
                            nextTryUtc = DateTime.UtcNow.AddSeconds(5);
                        }
                        int delayMs = (int)Math.Max(0, (nextTryUtc - DateTime.UtcNow).TotalMilliseconds);
                        if (delayMs > 0) {
                            if (WaitHandle.WaitAny(handles, delayMs) == 0) break;
                            continue;
                        }
                        if (!IsBluetoothRadioReady()) {
                            if (radioWait == 0 || radioWait % 20 == 0) Log("Bluetooth radio not ready, waiting...");
                            radioWait++;
                            nextTryUtc = DateTime.UtcNow.AddSeconds(radioWait <= 10 ? 3 : 15);
                            continue;
                        }
                        if (radioWait > 0) { radioWait = 0; failCount = 0; }
                        string res;
                        bool ok = ConnectWithAutomateTrigger(cfg, stopEvent, out res);
                        if (res == "stopped") break;
                        if (failCount == 0 || ok || (failCount % 20 == 0)) Log("Reconnect attempt #" + (failCount + 1) + ": " + res);
                        failCount++;
                        int backoffSec = failCount <= 3 ? 5 : (failCount <= 10 ? 15 : (failCount <= 20 ? 30 : (failCount <= 40 ? 60 : 120)));
                        nextTryUtc = DateTime.UtcNow.AddSeconds(backoffSec);
                        if (ok && WaitHandle.WaitAny(handles, 5000) == 0) break;
                    }
                    Log("Daemon stopped.");
                } finally { SystemEvents.PowerModeChanged -= onPower; }
            }
        }
        return 0;
    }
}
