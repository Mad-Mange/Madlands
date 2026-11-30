using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// Login, character select/create, the in-game Esc menu and the settings window (UI Toolkit, FrontEnd.uxml).
    /// Talks to the account API through <see cref="AccountClient"/> and hands the chosen character
    /// to <see cref="NetworkController"/>. Async calls resume on the Unity main thread.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class FrontEndController : MonoBehaviour
    {
        private const string LastUserKey = "madlands.lastUser";
        private const string LastServerKey = "madlands.lastServer";
        private const string LastCharacterKey = "madlands.lastCharacter";
        private const float DeleteConfirmSeconds = 5f;

        [SerializeField] private NetworkController network;
        [SerializeField] private HudController hud;

        private AccountClient _account;
        private CharacterListResponse _list;
        private ulong _selectedId;
        private ulong _pendingDeleteId;
        private float _pendingDeleteUntil;

        private VisualElement _root, _loginScreen, _charactersScreen, _createScreen, _busyOverlay, _gameMenu;
        private TextField _username, _password, _server, _createName;
        private Label _loginStatus, _charactersStatus, _createStatus, _realmLabel, _busyLabel, _charactersEmpty;
        private ScrollView _characterList;
        private DropdownField _raceDropdown, _classDropdown;
        private Image _createPreviewImage;
        private Label _createPreviewCaption;
        private CharacterPreview _createPreview;
        private Button _quickLogin;
        private SettingsUi _settings;
        private PanelSettings _panelSettings;
        private float _originalScale = 1f;

        private ClientSettings Settings => network.Settings;

        private void Awake()
        {
            if (network == null) network = GetComponent<NetworkController>();
            if (hud == null) hud = GetComponent<HudController>();
            Preferences.ApplyDisplay();
            Preferences.ApplyGraphics();
        }

        private void OnDestroy()
        {
            Preferences.Changed -= ApplyUiScale;
#if UNITY_EDITOR
            // The panel settings are an asset: in the editor a runtime change would stick to it.
            if (_panelSettings != null) _panelSettings.scale = _originalScale;
#endif
        }

        private void ApplyUiScale()
        {
            if (_panelSettings != null) _panelSettings.scale = _originalScale * Preferences.UiScale;
        }

        private void OnEnable()
        {
            var doc = GetComponent<UIDocument>();
            var r = doc.rootVisualElement;
            r.pickingMode = PickingMode.Ignore;
            Loc.Apply(r);
            if (_panelSettings == null && doc.panelSettings != null)
            {
                _panelSettings = doc.panelSettings;
                _originalScale = _panelSettings.scale;
                Preferences.Changed += ApplyUiScale;
                ApplyUiScale();
            }

            _root = r.Q("root");
            _loginScreen = r.Q("login-screen");
            _charactersScreen = r.Q("characters-screen");
            _createScreen = r.Q("create-screen");
            _busyOverlay = r.Q("busy-overlay");
            _gameMenu = r.Q("game-menu");
            _username = r.Q<TextField>("login-username");
            _password = r.Q<TextField>("login-password");
            _password.isPasswordField = true;
            _server = r.Q<TextField>("login-server");
            _quickLogin = r.Q<Button>("quick-login-button");
            _createName = r.Q<TextField>("create-name");
            _loginStatus = r.Q<Label>("login-status");
            _charactersStatus = r.Q<Label>("characters-status");
            _createStatus = r.Q<Label>("create-status");
            _realmLabel = r.Q<Label>("realm-label");
            _busyLabel = r.Q<Label>("busy-label");
            _charactersEmpty = r.Q<Label>("characters-empty");
            _characterList = r.Q<ScrollView>("character-list");
            _raceDropdown = r.Q<DropdownField>("create-race");
            _classDropdown = r.Q<DropdownField>("create-class");
            _createPreviewImage = r.Q<Image>("create-preview");
            _createPreviewCaption = r.Q<Label>("create-preview-caption");
            _classDropdown.RegisterValueChangedCallback(OnPreviewSelectionChanged);
            _raceDropdown.RegisterValueChangedCallback(OnPreviewSelectionChanged);
            r.Q<Label>("version-label").text = $"v{Application.version} · protocol {ProtocolVersion.Current}";

            r.Q<Button>("login-button").clicked += () => _ = LoginAsync(register: false);
            r.Q<Button>("register-button").clicked += () => _ = LoginAsync(register: true);
            _quickLogin.text = Loc.T("login.quickAs", ClientSettings.QuickLoginAccount);
            _quickLogin.clicked += () => _ = QuickLoginAsync();
            _server.RegisterValueChangedCallback(_ => UpdateQuickLogin());
            r.Q<Button>("enter-world-button").clicked += EnterWorld;
            r.Q<Button>("create-new-button").clicked += ShowCreate;
            r.Q<Button>("delete-button").clicked += () => _ = DeleteSelectedAsync();
            r.Q<Button>("logout-button").clicked += () => _ = LogoutAsync();
            r.Q<Button>("create-button").clicked += () => _ = CreateAsync();
            r.Q<Button>("create-cancel-button").clicked += () => Show(_charactersScreen);
            r.Q<Button>("menu-resume-button").clicked += () => SetMenuOpen(false);
            // Settings sit above everything, the menu included.
            var settingsLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            settingsLayer.AddToClassList("layer");
            _root.Add(settingsLayer);
            _settings = new SettingsUi(settingsLayer);
            r.Q<Button>("menu-settings-button").clicked += _settings.Open;
            r.Q<Button>("menu-layout-button").clicked += () =>
            {
                SetMenuOpen(false);
                hud?.LayoutEditor?.Begin();
            };
            r.Q<Button>("login-settings-button").clicked += _settings.Open;
            r.Q<Button>("menu-logout-button").clicked += () => { SetMenuOpen(false); network.LeaveWorld(); };
            r.Q<Button>("menu-quit-button").clicked += Application.Quit;

            // Enter submits, like any login form.
            _password.RegisterCallback<KeyDownEvent>(e => { if (IsSubmit(e)) _ = LoginAsync(register: false); }, TrickleDown.TrickleDown);
            _createName.RegisterCallback<KeyDownEvent>(e => { if (IsSubmit(e)) _ = CreateAsync(); }, TrickleDown.TrickleDown);

            network.EnteredWorld += OnEnteredWorld;
            network.LeftWorld += OnLeftWorld;
            network.LeftMap += OnLeftMap;
        }

        private void OnDisable()
        {
            _classDropdown?.UnregisterValueChangedCallback(OnPreviewSelectionChanged);
            _raceDropdown?.UnregisterValueChangedCallback(OnPreviewSelectionChanged);
            ClosePreview();
            network.EnteredWorld -= OnEnteredWorld;
            network.LeftWorld -= OnLeftWorld;
            network.LeftMap -= OnLeftMap;
        }

        private void Start()
        {
            if (hud != null && hud.DeveloperMenu != null) hud.DeveloperMenu.GameMenuRequested += () => SetMenuOpen(true);
            _server.value = Settings.Server != "127.0.0.1" ? Settings.Server : PlayerPrefsGet(LastServerKey, Settings.Server);
            _username.value = Settings.User ?? PlayerPrefsGet(LastUserKey, "");
            UpdateQuickLogin();
            Show(_loginScreen);
            if (System.Array.IndexOf(Settings.OpenWindows, "settings") >= 0) _settings.Open();
            if (System.Array.IndexOf(Settings.OpenWindows, "sound") >= 0) _settings.OpenSound();
            if (Settings.AutoConnect) _ = AutoConnectAsync();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (_settings.IsOpen)
            {
                // The settings window takes the keyboard (rebinding); Esc only concerns it.
                InputGate.MenuOpen = true;
                _settings.Update();
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    _settings.HandleEscape();
                    if (!_settings.IsOpen) InputGate.MenuOpen = IsVisible(_gameMenu) || !network.InWorld;
                }
                return;
            }
            // Esc closes the menu, else the chat line, windows, the developer menu or the target (HUD), else opens
            // a menu: for GMs the developer menu (docs/GMMenu; Shift+Esc or its "Game menu" button for this one).
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && network.InWorld)
            {
                if (IsVisible(_gameMenu)) SetMenuOpen(false);
                else if (hud == null || !hud.HandleEscape())
                {
                    var developer = hud != null ? hud.DeveloperMenu : null;
                    if (developer != null && developer.IsAvailable && developer.OpensOnEscape && !keyboard.shiftKey.isPressed) developer.Open();
                    else SetMenuOpen(true);
                }
            }
            // Enter on the character screen enters the world with the selected character.
            if (keyboard != null && IsVisible(_charactersScreen) && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                EnterWorld();
            if (_pendingDeleteId != 0 && Time.time > _pendingDeleteUntil) _pendingDeleteId = 0;
        }

        // ------------------------------------------------------------------ login

        private async Task LoginAsync(bool register)
        {
            if (IsVisible(_busyOverlay)) return;
            EnsureAccountClient();
            SetStatus(_loginStatus, "");
            SetBusy(Loc.T(register ? "login.creatingAccount" : "login.loggingIn"));
            var response = register
                ? await _account.RegisterAsync(_username.value, _password.value)
                : await _account.LoginAsync(_username.value, _password.value);
            SetBusy(null);
            if (!response.Ok)
            {
                SetStatus(_loginStatus, response.Message);
                return;
            }
            await OnLoggedInAsync();
        }

        /// <summary>
        /// Temporary playtest shortcut: logs in to <see cref="ClientSettings.QuickLoginAccount"/> with the
        /// dev password, creating the account if it does not exist.
        /// </summary>
        private async Task QuickLoginAsync()
        {
            if (IsVisible(_busyOverlay)) return;
            EnsureAccountClient();
            SetStatus(_loginStatus, "");
            string account = ClientSettings.QuickLoginAccount;
            SetBusy(Loc.T("login.loggingInAs", account));
            var response = await _account.LoginOrRegisterAsync(account, ClientSettings.DevPassword);
            SetBusy(null);
            if (!response.Ok)
            {
                SetStatus(_loginStatus, response.Result == ApiResultCode.InvalidCredentials
                    ? $"'{account}' has another password. Give it the dev password with: Madlands.Server set-password {account} {ClientSettings.DevPassword}"
                    : response.Message);
                return;
            }
            _username.value = account;
            await OnLoggedInAsync();
        }

        private async Task OnLoggedInAsync()
        {
            PlayerPrefs.SetString(LastUserKey, _username.value.Trim());
            PlayerPrefs.SetString(LastServerKey, _server.value.Trim());
            _password.value = "";
            await ShowCharactersAsync();
        }

        /// <summary>The quick-login button is a playtest shortcut: only offered for servers on this machine or the local network.</summary>
        private void UpdateQuickLogin() => _quickLogin.EnableInClassList("hidden", !IsLocalNetwork(_server.value));

        private async Task AutoConnectAsync()
        {
            EnsureAccountClient();
            SetBusy(Loc.T("login.loggingInAs", Settings.User));
            var auth = await _account.LoginOrRegisterAsync(Settings.User, Settings.Password);
            if (!auth.Ok)
            {
                SetBusy(null);
                SetStatus(_loginStatus, auth.Message);
                return;
            }
            if (!await RefreshCharactersAsync()) return;

            var wanted = NameRules.NormalizeCharacterName(Settings.CharacterName);
            var existing = _list.Characters.FirstOrDefault(c => c.Name == wanted);
            if (existing.Id == 0 && wanted != null && _list.Races.Count > 0 && _list.Classes.Count > 0)
            {
                var created = await _account.CreateCharacterAsync(wanted, Pick(_list.Races, Settings.RaceName), Pick(_list.Classes, Settings.ClassName));
                if (created.Ok)
                {
                    existing = created.Character;
                    await RefreshCharactersAsync();
                }
                else SetStatus(_charactersStatus, created.Message);
            }
            SetBusy(null);
            Show(_charactersScreen);
            if (existing.Id != 0) Select(existing.Id);
            if (Settings.AutoEntersWorld && existing.Id != 0) EnterWorld();
        }

        /// <summary>-class / -race: a name (prefix) or id; the first option otherwise.</summary>
        private static byte Pick(List<NamedOption> options, string wanted)
        {
            if (!string.IsNullOrEmpty(wanted))
            {
                foreach (var o in options)
                    if (o.Name.StartsWith(wanted, System.StringComparison.OrdinalIgnoreCase) || o.Id.ToString() == wanted) return o.Id;
            }
            return options[0].Id;
        }

        private async Task LogoutAsync()
        {
            if (_account != null) await _account.LogoutAsync();
            _list = null;
            _selectedId = 0;
            SetStatus(_loginStatus, "");
            Show(_loginScreen);
        }

        private void EnsureAccountClient()
        {
            string url = Settings.AutoConnect ? Settings.AccountApiUrl : AccountClient.BaseUrlFor(_server.value);
            if (_account != null && _account.BaseUrl == url) return;
            _account?.Dispose();
            _account = new AccountClient(url);
        }

        // ------------------------------------------------------------------ characters

        private async Task ShowCharactersAsync(string status = "")
        {
            Show(_charactersScreen);
            SetStatus(_charactersStatus, status, ok: false);
            await RefreshCharactersAsync();
        }

        /// <returns>False if the session expired (the login screen is shown instead).</returns>
        private async Task<bool> RefreshCharactersAsync()
        {
            var list = await _account.GetCharactersAsync();
            if (list.Result == ApiResultCode.Unauthorized)
            {
                SetBusy(null);
                Show(_loginScreen);
                SetStatus(_loginStatus, list.Message);
                return false;
            }
            if (!list.Ok)
            {
                SetStatus(_charactersStatus, list.Message);
                return true;
            }

            _list = list;
            var auth = _account.LastAuth;
            _realmLabel.text = auth != null ? Loc.T("characters.realm", auth.RealmName, list.Characters.Count, list.MaxCharacters) : "";
            _characterList.Clear();
            foreach (var c in list.Characters) _characterList.Add(CreateEntry(c));
            _charactersEmpty.style.display = list.Characters.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            if (list.Characters.All(c => c.Id != _selectedId)) _selectedId = LastPlayedOrFirst(list.Characters);
            Select(_selectedId);
            return true;
        }

        private VisualElement CreateEntry(CharacterSummary c)
        {
            var entry = new VisualElement { userData = c.Id };
            entry.AddToClassList("character-entry");
            // The level in a round badge like the portrait in the game, then the name over race and class.
            var level = new Label(c.Level.ToString(System.Globalization.CultureInfo.InvariantCulture));
            level.AddToClassList("character-level");
            var name = new Label(c.Name);
            name.AddToClassList("character-name");
            var details = new Label(Loc.T("characters.details", OptionName(_list.Races, c.Race), OptionName(_list.Classes, c.Class)));
            details.AddToClassList("character-details");
            var text = new VisualElement();
            text.AddToClassList("character-text");
            text.Add(name);
            text.Add(details);
            entry.Add(level);
            entry.Add(text);
            entry.RegisterCallback<ClickEvent>(e =>
            {
                Select(c.Id);
                if (e.clickCount == 2) EnterWorld();
            });
            return entry;
        }

        private void Select(ulong id)
        {
            _selectedId = id;
            foreach (var child in _characterList.Children())
                child.EnableInClassList("selected", child.userData is ulong childId && childId == id);
        }

        private void EnterWorld()
        {
            var auth = _account?.LastAuth;
            if (_selectedId == 0 || auth == null || IsVisible(_busyOverlay)) return;
            PlayerPrefs.SetString(LastCharacterKey, _selectedId.ToString());
            SetStatus(_charactersStatus, "");
            SetBusy(Loc.T("characters.entering"));
            // A dev server bound to loopback announces 127.0.0.1; if we reached its API on another
            // address, the game port is on that address too.
            string apiHost = new System.Uri(_account.BaseUrl).Host;
            string host = IsLoopback(auth.RealmHost) && !IsLoopback(apiHost) ? apiHost : auth.RealmHost;
            network.EnterWorld(host, auth.RealmPort, _account.SessionToken, _selectedId);
        }

        private async Task DeleteSelectedAsync()
        {
            if (_selectedId == 0 || _list == null) return;
            var character = _list.Characters.First(c => c.Id == _selectedId);
            if (_pendingDeleteId != _selectedId)
            {
                _pendingDeleteId = _selectedId;
                _pendingDeleteUntil = Time.time + DeleteConfirmSeconds;
                SetStatus(_charactersStatus, Loc.T("characters.confirmDelete", character.Name));
                return;
            }
            _pendingDeleteId = 0;
            var result = await _account.DeleteCharacterAsync(character.Id);
            SetStatus(_charactersStatus, result.Ok ? $"{character.Name} was deleted." : result.Message, result.Ok);
            await RefreshCharactersAsync();
        }

        private void ShowCreate()
        {
            if (_list == null) return;
            _raceDropdown.choices = _list.Races.Select(r => r.Name).ToList();
            _classDropdown.choices = _list.Classes.Select(c => c.Name).ToList();
            if (_raceDropdown.index < 0) _raceDropdown.index = 0;
            if (_classDropdown.index < 0) _classDropdown.index = 0;
            _createName.value = "";
            SetStatus(_createStatus, "");
            Show(_createScreen);
            if (_createPreview == null)
            {
                _createPreview = new GameObject("Character preview stage").AddComponent<CharacterPreview>();
                _createPreview.Initialize(_createPreviewImage);
            }
            RefreshPreview();
            _createName.Focus();
        }

        private void OnPreviewSelectionChanged(ChangeEvent<string> evt) => RefreshPreview();

        private void RefreshPreview()
        {
            if (_createPreview == null || _list == null || _classDropdown.index < 0 || _classDropdown.index >= _list.Classes.Count) return;
            var selected = _list.Classes[_classDropdown.index];
            _createPreviewCaption.text = _createPreview.ShowClass(selected.Id) ? selected.Name : Loc.T("create.previewUnavailable");
        }

        private void ClosePreview()
        {
            if (_createPreview == null) return;
            _createPreview.gameObject.SetActive(false);
            Destroy(_createPreview.gameObject);
            _createPreview = null;
        }

        private async Task CreateAsync()
        {
            if (_list == null || IsVisible(_busyOverlay)) return;
            var name = NameRules.NormalizeCharacterName(_createName.value);
            if (name == null)
            {
                SetStatus(_createStatus, Loc.T("create.nameRules", NameRules.CharacterNameMin, NameRules.CharacterNameMax));
                return;
            }
            SetBusy(Loc.T("create.creating", name));
            var race = _list.Races[Mathf.Max(0, _raceDropdown.index)].Id;
            var cls = _list.Classes[Mathf.Max(0, _classDropdown.index)].Id;
            var created = await _account.CreateCharacterAsync(name, race, cls);
            SetBusy(null);
            if (!created.Ok)
            {
                SetStatus(_createStatus, created.Message);
                return;
            }
            _selectedId = created.Character.Id;
            await ShowCharactersAsync();
        }

        // ------------------------------------------------------------------ world transitions

        /// <summary>
        /// True while the loading screen of a map change is up, including the first frames of the new map it still covers
        /// (the playtest controller counts that time as loading, not as the game's frame rate).
        /// </summary>
        public static bool ChangingMaps { get; private set; }

        /// <summary>The loading screen stays up at most this long after the new map is in place, waiting for it to settle.</summary>
        private const float SettleSeconds = 3f;
        /// <summary>A frame this fast means the new map has built what it builds on its first frames (water, ground cover).</summary>
        private const float SettledFrameSeconds = 0.05f;

        /// <summary>On the road to another map (docs/Biomes): a loading screen naming the region until it has loaded.</summary>
        private void OnLeftMap()
        {
            var biome = network.Client.CurrentBiome;
            ChangingMaps = true;
            SetBusy(biome != null ? Loc.T("travel.loading", biome.Name) : Loc.T("common.wait"));
        }

        private void OnEnteredWorld()
        {
            Show(null);
            if (ChangingMaps) StartCoroutine(HideLoadingWhenSettled());
            else SetBusy(null);
        }

        /// <summary>
        /// The new map's first frames are slow (its creatures' models, the water and the ground cover are built as they
        /// first show): keep them behind the loading screen until frames come quickly again.
        /// </summary>
        private System.Collections.IEnumerator HideLoadingWhenSettled()
        {
            float until = Time.unscaledTime + SettleSeconds;
            int quick = 0;
            while (quick < 3 && Time.unscaledTime < until && network.InWorld)
            {
                yield return null;
                quick = Time.unscaledDeltaTime < SettledFrameSeconds ? quick + 1 : 0;
            }
            ChangingMaps = false;
            if (network.InWorld) SetBusy(null);
        }

        private void OnLeftWorld(string reason, RejectReason? rejectReason)
        {
            ChangingMaps = false;
            SetMenuOpen(false);
            SetBusy(null);
            if (_account == null || rejectReason == RejectReason.InvalidSession)
            {
                Show(_loginScreen);
                SetStatus(_loginStatus, rejectReason == RejectReason.InvalidSession ? Loc.T("login.sessionExpired") : reason);
                return;
            }
            bool userLeft = reason == "DisconnectPeerCalled";
            _ = ShowCharactersAsync(userLeft ? "" : Loc.T("login.disconnected", reason));
        }

        // ------------------------------------------------------------------ helpers

        private void Show(VisualElement screen)
        {
            if (screen != _createScreen) ClosePreview();
            // A hidden text field must not keep the keyboard focus (its Enter would submit the old form again).
            _root.panel?.focusController?.focusedElement?.Blur();
            foreach (var s in new[] { _loginScreen, _charactersScreen, _createScreen })
                s.EnableInClassList("hidden", s != screen);
            // In the world the root is transparent; on the front-end screens it hides the empty scene.
            _root.EnableInClassList("frontend", screen != null);
            // The login and character screens play the title theme; in the world the area decides.
            if (screen != null)
            {
                SoundSystem.Instance.SetMusic("music_title");
                SoundSystem.Instance.SetAmbience(null);
            }
            InputGate.MenuOpen = screen != null || IsVisible(_gameMenu);
            if (screen == _loginScreen) (_username.value.Length > 0 ? _password : _username).Focus();
        }

        private void SetMenuOpen(bool open)
        {
            _gameMenu.EnableInClassList("hidden", !open);
            if (!open) _settings.Close();
            InputGate.MenuOpen = open || !network.InWorld;
        }

        private void SetBusy(string message)
        {
            _busyOverlay.EnableInClassList("hidden", message == null);
            if (message != null) _busyLabel.text = message;
        }

        private static void SetStatus(Label label, string text, bool ok = false)
        {
            label.text = text ?? "";
            label.EnableInClassList("ok", ok);
        }

        private static bool IsVisible(VisualElement e) => !e.ClassListContains("hidden");

        private static bool IsSubmit(KeyDownEvent e) => e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;

        private static string OptionName(List<NamedOption> options, byte id)
        {
            foreach (var o in options) if (o.Id == id) return o.Name;
            return "?";
        }

        private static bool IsLoopback(string host) => host == "127.0.0.1" || host == "localhost" || host == "::1";

        /// <summary>This machine or a private network address (10/8, 172.16/12, 192.168/16).</summary>
        private static bool IsLocalNetwork(string server)
        {
            string host;
            try
            {
                host = new System.Uri(AccountClient.BaseUrlFor(server)).Host;
            }
            catch (System.UriFormatException)
            {
                return false;
            }
            if (host == "localhost") return true;
            if (!System.Net.IPAddress.TryParse(host.Trim('[', ']'), out var ip)) return false;
            if (System.Net.IPAddress.IsLoopback(ip)) return true;
            var b = ip.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168));
        }

        private static ulong LastPlayedOrFirst(IReadOnlyList<CharacterSummary> characters)
        {
            if (characters.Count == 0) return 0;
            string last = PlayerPrefsGet(LastCharacterKey, "");
            foreach (var c in characters)
                if (c.Id.ToString() == last) return c.Id;
            return characters[0].Id;
        }

        private static string PlayerPrefsGet(string key, string fallback)
        {
            try
            {
                return PlayerPrefs.GetString(key, fallback);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
