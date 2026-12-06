using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

// Offers a newer dll from the main menu and restarts into it; the loaded assembly is locked, so a
// throwaway script swaps it after exit. Only the blocking transfers run off the main thread.
public class RandomizerUpdater : MonoBehaviour {
    public static string LatestVersion { get; private set; }

    public static bool UpdateAvailable { get; private set; }

    // set once the player commits, so the menu item stops responding
    public static bool Busy { get; private set; }

    // its restart question is on the quit prompt, which nothing else may borrow meanwhile
    public static bool PromptShown { get { return s_okHandler != null; } }

    public static string Status { get; private set; }

    public static void Initialize() {
        Instance = new GameObject("randomizerUpdater").AddComponent<RandomizerUpdater>();
    }

    public void Awake() {
        // Unity paths and the sidecar extract: main thread only
        s_dataPath = Application.dataPath;
        s_exeDir = string.IsNullOrEmpty(s_dataPath) ? Environment.CurrentDirectory : Path.GetDirectoryName(s_dataPath);
        s_steamGame = SteamId("SteamGameId") ?? SteamId("SteamAppId");
        s_steamApp = SteamId("SteamAppId") ?? s_steamGame;

        if (!NativeWebSocket.Load() || !NativeWebSocket.HttpAvailable) {
            Log("updater: sidecar has no http support; update check skipped");
            return;
        }

        Run(CheckThread);
    }

    public void Update() {
        DrainLog();
        RefreshMenuItem();

        if (m_confirmPending) {
            m_confirmPending = false;
            ShowRestartPrompt();
        }

        if (m_restartPending) {
            m_restartPending = false;
            Application.Quit();
        }
    }

    // called before the quit-time log flush
    public static void ApplyOnQuit() {
        if (s_applyOnQuit && !s_scriptStarted && Instance != null) {
            Instance.StartScript(false);
        }
    }

    // the check can land either side of the title screen being built, so Update adds the entry
    public static void BindMainMenu(CleverMenuItemSelectionManager menu, CleverMenuItemSelectionManager exitScreen) {
        s_mainMenu = menu;
        s_exitScreen = exitScreen;
        s_menuItem = null;
        s_shownStatus = null;
        s_borrowed.Clear();
        s_okHandler = null;
        s_cancelHandler = null;
    }

    private static void RefreshMenuItem() {
        if (!UpdateAvailable || s_mainMenu == null) {
            return;
        }

        try {
            if (s_menuItem == null) {
                s_shownStatus = $"UPDATE TO {LatestVersion}";
                var template = s_mainMenu.MenuItems[0];
                s_mainMenu.AddMenuItem(s_shownStatus, s_mainMenu.MenuItems.Count - 1, StartUpdate);
                s_menuItem = s_mainMenu.MenuItems[s_mainMenu.MenuItems.Count - 2];

                // AddMenuItem reparents keeping world scale, dividing the clone by the menu's own
                s_menuItem.transform.localScale = template.transform.localScale;

                // the clone keeps MenuItems[0]'s "start game" action; PressedCallback only adds to it
                s_menuItem.Pressed = null;
                return;
            }

            if (Status != null && Status != s_shownStatus) {
                s_shownStatus = Status;
                s_menuItem.GetComponentInChildren<MessageBox>().SetMessage(new MessageDescriptor(Status));
            }
        } catch (Exception e) {
            Log($"updater: could not add menu item: {e.Message}");
            s_mainMenu = null;
        }
    }

    public static void StartUpdate() {
        if (Busy || !UpdateAvailable) {
            return;
        }

        Busy = true;
        if (s_applyOnQuit) {
            // already downloaded: just ask again
            Instance.m_confirmPending = true;
            return;
        }

        Status = "Downloading...";
        Run(Instance.UpdateThread);
    }

    private static void Run(ThreadStart body) {
        // the sidecar's http calls block until the transfer finishes
        var thread = new Thread(body);
        thread.IsBackground = true;
        thread.Start();
    }

    private static void CheckThread() {
        try {
            var scratch = Path.Combine(Path.GetTempPath(), "orirando_version.txt");

            // two tries: a boot-time TLS request can fail once
            var status = 0;
            for (var attempt = 0; attempt < 2; attempt++) {
                status = NativeWebSocket.HttpDownload($"{RandomizerSyncManager.WebBase()}/version/latest", scratch);
                if (status == 200) {
                    break;
                }

                Log($"updater: version check attempt {attempt + 1} gave {status} "
                    + $"({NativeWebSocket.GetLastHttpError()})");
                Thread.Sleep(500);
            }

            if (status != 200) {
                return;
            }

            var latest = File.ReadAllText(scratch).Trim();
            File.Delete(scratch);
            if (!IsNewer(latest, Randomizer.VERSION)) {
                Log($"updater: up to date (running {Randomizer.VERSION}, latest {latest})");
                return;
            }

            if (IsSymlink(ManagedDll)) {
                // a dev install links the assembly at its build output; moving over it replaces the link
                Log($"updater: {latest} available, but {ManagedDll} is a link; not offering to update");
                return;
            }

            LatestVersion = latest;
            UpdateAvailable = true;
            Log($"updater: {latest} available (running {Randomizer.VERSION})");
        } catch (Exception e) {
            Log($"updater: version check failed: {e}");
        }
    }

    private void UpdateThread() {
        try {
            var staged = ManagedDll + ".new";
            var status = NativeWebSocket.HttpDownload($"{RandomizerSyncManager.WebBase()}/dll", staged);
            if (status != 200) {
                Fail($"download failed ({status}: {NativeWebSocket.GetLastHttpError()})");
                return;
            }

            // a truncated download or an error page must never reach the swap
            var size = new FileInfo(staged).Length;
            if (size < 1000000L) {
                File.Delete(staged);
                Fail($"download was only {size} bytes");
                return;
            }

            // hand back to the main thread: the prompt is UI work
            m_staged = staged;
            Status = "Ready to restart";
            m_confirmPending = true;
        } catch (Exception e) {
            Fail(e.Message);
        }
    }

    // Borrows the quit confirmation: it hides the menu, takes new text at once, and its OK quits,
    // which is what the swap script waits for.
    private void ShowRestartPrompt() {
        if (s_exitScreen == null || s_exitScreen.MenuItems.Count < 2) {
            Log("updater: no quit screen to borrow; restarting directly");
            StartScript(true);
            return;
        }

        try {
            Borrow(FindTitle(s_exitScreen), "Restart to apply update?");
            Borrow(Label(s_exitScreen.MenuItems[0]), "RESTART");
            Borrow(Label(s_exitScreen.MenuItems[1]), "LATER");

            s_okHandler = delegate { StartScript(true); };
            s_exitScreen.MenuItems[0].PressedCallback += s_okHandler;

            s_cancelHandler = delegate {
                RestoreExitScreen();
                Later();
            };
            s_exitScreen.MenuItems[1].PressedCallback += s_cancelHandler;

            TitleScreenManager.SetScreen(TitleScreenManager.Screen.ExitGame);
        } catch (Exception e) {
            Log($"updater: prompt failed ({e.Message}); restarting directly");
            RestoreExitScreen();
            StartScript(true);
        }
    }

    private static void Borrow(MessageBox box, string text) {
        if (box == null) {
            return;
        }

        s_borrowed.Add(new KeyValuePair<MessageBox, MessageProvider>(box, box.MessageProvider));
        box.SetMessage(new MessageDescriptor(text));
    }

    // everything borrowed goes back, or the next real quit asks our question and runs our handler
    private static void RestoreExitScreen() {
        foreach (var borrowed in s_borrowed) {
            if (borrowed.Key != null && borrowed.Value != null) {
                borrowed.Key.SetMessageProvider(borrowed.Value);
            }
        }

        s_borrowed.Clear();
        if (s_exitScreen != null && s_exitScreen.MenuItems.Count >= 2) {
            if (s_okHandler != null) {
                s_exitScreen.MenuItems[0].PressedCallback -= s_okHandler;
            }

            if (s_cancelHandler != null) {
                s_exitScreen.MenuItems[1].PressedCallback -= s_cancelHandler;
            }
        }

        s_okHandler = null;
        s_cancelHandler = null;
    }

    // the question, as opposed to the OK/CANCEL labels
    private static MessageBox FindTitle(CleverMenuItemSelectionManager screen) {
        foreach (var box in screen.GetComponentsInChildren<MessageBox>(true)) {
            if (box.GetComponentInParent<CleverMenuItem>() == null) {
                return box;
            }
        }

        return null;
    }

    private static MessageBox Label(CleverMenuItem item) {
        var boxes = item.GetComponentsInChildren<MessageBox>(true);
        return boxes.Length == 0 ? null : boxes[0];
    }

    // the download stays staged and is swapped in when the game quits
    private static void Later() {
        s_applyOnQuit = true;
        Busy = false;
        Status = "UPDATE PENDING";
    }

    private static void Fail(string reason) {
        Log($"updater: {reason}");
        Status = "Update failed, see randomizer.log";
        Busy = false;
    }

    // main thread only; logs directly, since at quit a queued line is never drained
    private void StartScript(bool relaunch) {
        try {
            var steam = relaunch && s_steamGame != null && !RandomizerUnityLog.UnderWine;
            var exitLock = Path.Combine(Path.GetTempPath(), "orirando_update.lock");
            HoldUntilExit(exitLock);
            var script = Path.Combine(Path.GetTempPath(), "orirando_update.bat");
            var text = UpdateScript(m_staged, ManagedDll, s_exeDir, exitLock, relaunch, steam ? s_steamGame : null,
                s_steamApp);
            File.WriteAllText(script, text, new UTF8Encoding(false));

            if (steam) {
                // Steam counts its whole job as the game and forbids breakaway; Explorer runs it outside, in a console
                var shell = new ProcessStartInfo("explorer.exe", $"\"{script}\"");
                shell.UseShellExecute = false;
                Process.Start(shell);
            } else {
                var info = new ProcessStartInfo("cmd.exe", $"/c \"{script}\"");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.WorkingDirectory = s_exeDir;
                Process.Start(info);
            }

            s_scriptStarted = true;
            var then = !relaunch ? "swapping on quit" : steam ? "quitting for restart through Steam" : "quitting for restart";
            Randomizer.log($"updater: staged {m_staged}, {then}");
        } catch (Exception e) {
            Randomizer.log($"updater: could not start the swap: {e.Message}");
        }

        if (relaunch) {
            m_restartPending = true;
        }
    }

    // never closed, so the file is deleted exactly when the process ends; Wine's tasklist ignores /FI
    private static void HoldUntilExit(string path) {
        if (s_exitLock != IntPtr.Zero) {
            return;
        }

        var handle = CreateFileW(path, GenericWrite, 0, IntPtr.Zero, CreateAlways, TemporaryFile | DeleteOnClose,
            IntPtr.Zero);
        if (handle == InvalidHandle) {
            throw new IOException($"could not create {path} (error {Marshal.GetLastWin32Error()})");
        }

        s_exitLock = handle;
    }

    // UTF-8 without a BOM, read as UTF-8 once chcp has run; a path's % doubles or cmd expands it.
    // del "%~f0" must stay the last line: cmd reads a batch file line by line
    private static string UpdateScript(string staged, string dll, string dir, string exitLock, bool relaunch,
        string steamGame, string steamApp) {
        var script = new StringBuilder("@chcp 65001 >nul\r\n"
            + "@echo off\r\n"
            + "echo Updating the randomizer...\r\n"
            + ":wait\r\n"
            + $"if exist \"{Bat(exitLock)}\" (\r\n"
            + "  ping -n 2 127.0.0.1 >nul\r\n"
            + "  goto wait\r\n"
            + ")\r\n"
            + $"move /Y \"{Bat(staged)}\" \"{Bat(dll)}\"\r\n");

        if (steamGame != null) {
            // launch once Steam stops counting the old game as running, or after about 20 s
            script.Append("set n=0\r\n"
                + ":steam\r\n"
                + $"reg query \"HKCU\\Software\\Valve\\Steam\\Apps\\{steamApp}\" /v Running 2>nul | find \"0x1\" >nul\r\n"
                + "if not errorlevel 1 if %n% lss 20 (\r\n"
                + "  set /a n+=1\r\n"
                + "  ping -n 2 127.0.0.1 >nul\r\n"
                + "  goto steam\r\n"
                + ")\r\n"
                + $"start \"\" \"steam://rungameid/{steamGame}\"\r\n");
        } else if (relaunch) {
            var exe = Path.Combine(dir, "oriDE.exe");
            script.Append($"start \"\" /D \"{Bat(dir)}\" \"{Bat(exe)}\"{LaunchArgs()}\r\n");
        }

        return script.Append("del \"%~f0\"\r\n").ToString();
    }

    // a direct restart keeps the launch flags, e.g. -popupwindow
    private static string LaunchArgs() {
        var args = Environment.GetCommandLineArgs();
        var line = new StringBuilder();
        for (var i = 1; i < args.Length; i++) {
            line.Append($" \"{Bat(args[i])}\"");
        }

        return line.ToString();
    }

    private static string Bat(string path) {
        return path.Replace("%", "%%");
    }

    // digits only: the ids are written into the script
    private static string SteamId(string name) {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(value) || value == "0") {
            return null;
        }

        foreach (var c in value) {
            if (c < '0' || c > '9') {
                return null;
            }
        }

        return value;
    }

    // "4.2.15" is newer than "4.2.14"; anything unparseable is not
    private static bool IsNewer(string candidate, string running) {
        var left = Parse(candidate);
        var right = Parse(running);
        if (left == null || right == null) {
            return false;
        }

        for (var i = 0; i < 3; i++) {
            if (left[i] != right[i]) {
                return left[i] > right[i];
            }
        }

        return false;
    }

    private static int[] Parse(string version) {
        var parts = version.Split('.');
        if (parts.Length != 3) {
            return null;
        }

        var parsed = new int[3];
        for (var i = 0; i < 3; i++) {
            if (!int.TryParse(parts[i], out parsed[i])) {
                return null;
            }
        }

        return parsed;
    }

    private static bool IsSymlink(string path) {
        try {
            return File.Exists(path)
                && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == FileAttributes.ReparsePoint;
        } catch (Exception) {
            return false;
        }
    }

    private static string ManagedDll {
        get { return Path.Combine(s_dataPath, Path.Combine("Managed", "Assembly-CSharp.dll")); }
    }

    // Randomizer.log is main-thread only; workers queue here and Update drains
    private static void Log(string message) {
        lock (s_pending) {
            s_pending.Add(message);
        }
    }

    private static void DrainLog() {
        lock (s_pending) {
            if (s_pending.Count == 0) {
                return;
            }

            foreach (var message in s_pending) {
                Randomizer.log(message);
            }

            s_pending.Clear();
        }
    }

    public static RandomizerUpdater Instance;

    private static readonly List<string> s_pending = new List<string>();

    private static string s_dataPath;

    private static string s_exeDir;

    // null unless Steam launched the game
    private static string s_steamGame;

    private static string s_steamApp;

    private static bool s_applyOnQuit;

    private static bool s_scriptStarted;

    private static IntPtr s_exitLock;

    private static CleverMenuItemSelectionManager s_mainMenu;

    private static CleverMenuItemSelectionManager s_exitScreen;

    private static readonly List<KeyValuePair<MessageBox, MessageProvider>> s_borrowed =
        new List<KeyValuePair<MessageBox, MessageProvider>>();

    private static Action s_okHandler;

    private static Action s_cancelHandler;

    private static CleverMenuItem s_menuItem;

    private static string s_shownStatus;

    private volatile bool m_restartPending;

    private volatile bool m_confirmPending;

    private string m_staged;

    private const uint GenericWrite = 0x40000000;

    private const uint CreateAlways = 2;

    private const uint TemporaryFile = 0x100;

    private const uint DeleteOnClose = 0x04000000;

    private static readonly IntPtr InvalidHandle = new IntPtr(-1);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);
}
