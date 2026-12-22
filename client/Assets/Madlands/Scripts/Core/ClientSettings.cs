using System;
using System.Globalization;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// Command-line options, used for quick testing and automated verification:
    ///   Madlands.exe -name Alice -autoconnect            (dev: logs in as "alice", creating account + character)
    ///   Madlands.exe -user alice -password secret1 -character Alice -autoconnect
    ///   Madlands.exe -server 192.168.1.10 -httpport 7780
    ///   Madlands.exe -autoconnect -stopat charselect     (stop at the character screen)
    ///   Madlands.exe -autoconnect -screenshot shot.png -screenshotdelay 6 -quitafter 10
    ///   -screenshotburst 8 (eight pictures a quarter second apart, shot_1.png .. shot_8.png: spell effects in flight)
    ///   Framing for screenshots: -campitch 30 -camdistance 25 -camyaw 40 -hidedebug, -face 180 (turns the character
    ///   to that compass direction once in the world: 0 north, 90 east), -timeofday 22 (the world's clock stands at
    ///   that hour, 0-24, instead of following the server: night pictures)
    ///   Combat checks: -class shardmage (new characters), -exec ".level 5;.spawn 2" (chat lines
    ///   sent after entering the world), -autofight (targets the nearest enemy and fights it)
    ///   Item and quest checks: -open bags,character,questlog (windows), -talkto "Old Tamsin" (opens
    ///   that NPC's dialog), -quest 1 (with -talkto: shows that quest's page), -loot (opens the loot
    ///   of nearby corpses), -tooltip 1224 (shows the tooltip of that item in the open bags),
    ///   -equip 1020,1210 (equips those items from the bags), -gather (gathers objects in reach, like mushrooms, or opens a chest)
    ///   Action bar checks: -baritems 2=4003,13=4008 (puts items onto buttons 1-24, as if dragged from the bags),
    ///   -pressbar 13,2 (presses those buttons once, a second apart)
    /// </summary>
    public sealed class ClientSettings
    {
        /// <summary>Password used by -autoconnect when none is given. Development convenience only.</summary>
        public const string DevPassword = "madlands-dev";

        /// <summary>
        /// Temporary playtest shortcut: the login screen's quick-login button logs in to this account with
        /// <see cref="DevPassword"/>. Offered only for servers on this machine or the local network.
        /// </summary>
        public const string QuickLoginAccount = "mange";

        public string Server = "127.0.0.1";
        public int HttpPort = 7780;
        public string User;
        public string Password;
        public string CharacterName;
        public bool AutoConnect;
        /// <summary>"charselect" stops the auto-connect flow at the character screen.</summary>
        public string StopAt;
        public string ScreenshotPath;
        public float ScreenshotDelay = 5f;
        /// <summary>Pictures taken (more than one: numbered, a quarter second apart).</summary>
        public int ScreenshotBurst = 1;
        public float QuitAfter;
        public float? CameraPitch;
        public float? CameraDistance;
        public float? CameraYawOffset;
        public bool HideDebug;
        /// <summary>A compass direction (degrees) to turn the character to once in the world (-face).</summary>
        public float? FaceYaw;
        /// <summary>The hour the world's clock stands at (-timeofday, 0-24) instead of following the server: pictures.</summary>
        public float? TimeOfDay;
        /// <summary>No HUD at all (-hidehud): for pictures of the world.</summary>
        public bool HideHud;
        /// <summary>A HUD arrangement for this run only (-hudlayout, the interface editor's text): pictures; never saved.</summary>
        public string HudLayout;
        /// <summary>Test runs: run forward from the start (-autorun) or after some seconds in the world (-autorunafter), holding sprint (-sprint).</summary>
        public bool AutoRun;
        public float AutoRunAfter;
        public bool HoldSprint;
        /// <summary>Class name or id for characters created by -autoconnect.</summary>
        public string ClassName;
        /// <summary>Race name or id for characters created by -autoconnect.</summary>
        public string RaceName;
        /// <summary>Chat lines (usually GM commands) to send after entering the world, ';'-separated.</summary>
        public string[] Exec = new string[0];
        public bool AutoFight;
        /// <summary>Windows to open after entering the world (bags, character, questlog).</summary>
        public string[] OpenWindows = new string[0];
        /// <summary>Name of an NPC to talk to once the -exec lines ran.</summary>
        public string TalkTo;
        /// <summary>With TalkTo: a quest id to click in the dialog.</summary>
        public uint QuestId;
        /// <summary>Open the loot window of lootable corpses in reach.</summary>
        public bool AutoLoot;
        /// <summary>Gather objects in reach, or open a chest (a right-click on each).</summary>
        public bool AutoGather;
        /// <summary>Accept group invitations as they come (screenshots of the party frames, docs/Social).</summary>
        public bool AcceptGroup;
        /// <summary>An item id whose tooltip is shown once the bags are open.</summary>
        public uint TooltipItem;
        /// <summary>A world point (x, z) pointed at on the open world map, else on the minimap (quest circle tooltips).</summary>
        public float[] MapHover;
        /// <summary>A bag slot (1-4) whose slots are marked in the bags, as if the pointer were on it (screenshots).</summary>
        public int MarkBag;
        /// <summary>Item ids to equip from the bags once the -exec lines ran.</summary>
        public uint[] Equip = new uint[0];
        /// <summary>Items to put onto action bar buttons (button 1-24, item id) once in the world.</summary>
        public (int Button, uint Item)[] BarItems = new (int, uint)[0];
        /// <summary>Action bar buttons (1-24) to press once each, after the -baritems are placed.</summary>
        public int[] PressBar = new int[0];

        public string AccountApiUrl => "http://" + Server + ":" + HttpPort;

        /// <summary>True when the auto-connect flow goes all the way into the world.</summary>
        public bool AutoEntersWorld => AutoConnect && StopAt == null;

        public static ClientSettings FromCommandLine()
        {
            var s = new ClientSettings();
            var args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i].ToLowerInvariant())
                {
                    case "-server" when next != null:
                        s.Server = next;
                        i++;
                        break;
                    case "-httpport" when next != null:
                        s.HttpPort = int.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-user" when next != null:
                        s.User = next;
                        i++;
                        break;
                    case "-password" when next != null:
                        s.Password = next;
                        i++;
                        break;
                    case "-name" when next != null:
                    case "-character" when next != null:
                        s.CharacterName = next;
                        i++;
                        break;
                    case "-autoconnect":
                        s.AutoConnect = true;
                        break;
                    case "-stopat" when next != null:
                        s.StopAt = next.ToLowerInvariant();
                        i++;
                        break;
                    case "-screenshot" when next != null:
                        s.ScreenshotPath = next;
                        i++;
                        break;
                    case "-screenshotdelay" when next != null:
                        s.ScreenshotDelay = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-screenshotburst" when next != null:
                        s.ScreenshotBurst = Math.Max(1, int.Parse(next, CultureInfo.InvariantCulture));
                        i++;
                        break;
                    case "-quitafter" when next != null:
                        s.QuitAfter = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-campitch" when next != null:
                        s.CameraPitch = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-camdistance" when next != null:
                        s.CameraDistance = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-camyaw" when next != null:
                        s.CameraYawOffset = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-face" when next != null:
                        s.FaceYaw = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-hudlayout" when next != null:
                        s.HudLayout = next;
                        i++;
                        break;
                    case "-timeofday" when next != null:
                        s.TimeOfDay = Mathf.Repeat(float.Parse(next, CultureInfo.InvariantCulture), 24f);
                        i++;
                        break;
                    case "-hidedebug":
                        s.HideDebug = true;
                        break;
                    case "-hidehud":
                        s.HideHud = true;
                        break;
                    case "-autorun":
                        s.AutoRun = true;
                        break;
                    case "-autorunafter" when next != null:
                        s.AutoRun = true;
                        s.AutoRunAfter = float.Parse(next, CultureInfo.InvariantCulture);
                        i++;
                        break;
                    case "-sprint":
                        s.HoldSprint = true;
                        break;
                    case "-class" when next != null:
                        s.ClassName = next;
                        i++;
                        break;
                    case "-race" when next != null:
                        s.RaceName = next;
                        i++;
                        break;
                    case "-exec" when next != null:
                        s.Exec = next.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                        i++;
                        break;
                    case "-autofight":
                        s.AutoFight = true;
                        break;
                    case "-open" when next != null:
                        s.OpenWindows = next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        i++;
                        break;
                    case "-talkto" when next != null:
                        s.TalkTo = next;
                        i++;
                        break;
                    case "-quest" when next != null:
                        uint.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.QuestId);
                        i++;
                        break;
                    case "-loot":
                        s.AutoLoot = true;
                        break;
                    case "-gather":
                        s.AutoGather = true;
                        break;
                    case "-acceptgroup":
                        s.AcceptGroup = true;
                        break;
                    case "-equip" when next != null:
                        s.Equip = Array.ConvertAll(next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries),
                            id => uint.Parse(id, NumberStyles.Integer, CultureInfo.InvariantCulture));
                        i++;
                        break;
                    case "-baritems" when next != null:
                        s.BarItems = Array.ConvertAll(next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), entry =>
                        {
                            var parts = entry.Split('=');
                            return (int.Parse(parts[0], CultureInfo.InvariantCulture), uint.Parse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture));
                        });
                        i++;
                        break;
                    case "-pressbar" when next != null:
                        s.PressBar = Array.ConvertAll(next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), b => int.Parse(b, CultureInfo.InvariantCulture));
                        i++;
                        break;
                    case "-maphover" when next != null:
                        s.MapHover = Array.ConvertAll(next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), v => float.Parse(v, CultureInfo.InvariantCulture));
                        if (s.MapHover.Length != 2) s.MapHover = null;
                        i++;
                        break;
                    case "-tooltip" when next != null:
                        uint.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.TooltipItem);
                        i++;
                        break;
                    case "-markbag" when next != null:
                        int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.MarkBag);
                        i++;
                        break;
                }
            }

            if (s.AutoConnect)
            {
                if (s.CharacterName == null) s.CharacterName = "Player" + RandomLetters(3);
                if (s.User == null) s.User = s.CharacterName.ToLowerInvariant();
                if (s.Password == null) s.Password = DevPassword;
            }
            return s;
        }

        private static string RandomLetters(int count)
        {
            var chars = new char[count];
            for (int i = 0; i < count; i++) chars[i] = (char)('a' + UnityEngine.Random.Range(0, 26));
            return new string(chars);
        }
    }

    /// <summary>Set while a menu or text input owns the keyboard and mouse, so the game ignores them.</summary>
    public static class InputGate
    {
        /// <summary>A front-end screen or the Esc menu is open (keyboard and mouse belong to the UI).</summary>
        public static bool MenuOpen;
        /// <summary>The chat line has focus (the keyboard belongs to it; the mouse still steers).</summary>
        public static bool Typing;

        public static bool Blocked => MenuOpen;
        public static bool KeyboardBlocked => MenuOpen || Typing;
    }
}
