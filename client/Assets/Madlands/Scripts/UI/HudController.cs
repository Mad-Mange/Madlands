using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;
using Madlands.Shared.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// The in-game HUD (UI Toolkit, the "hud" part of FrontEnd.uxml): player and target frames,
    /// auras, cast bars, the action bar (keys 1-0, -, =), experience bar, error texts, chat,
    /// nameplates and floating combat text, and the item and quest windows (bags B, character C,
    /// quest log L, loot, vendors, NPC dialogs, quest tracker). Everything shown comes from
    /// ClientCore state; actions only ask the server (which checks everything again).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class HudController : MonoBehaviour
    {
        private const int SlotCount = ActionBarLayout.SlotCount;
        private const float ErrorSeconds = 2f;
        private const float NoticeSeconds = 3f;


        private sealed class Slot
        {
            public VisualElement Root;
            public VisualElement Icon;
            public VisualElement Shade;
            public Label Cooldown;
            public Label Key;
            /// <summary>How many of the slot's item are in the bags.</summary>
            public Label Count;
            public int Index;
            /// <summary>What the slot holds: a spell, or an item to use (0 for neither).</summary>
            public uint SpellId;
            public uint ItemId;
        }

        private sealed class AuraIcon
        {
            public VisualElement Root;
            public Label Time;
            public Label Stacks;
            public VisualElement Icon;
        }

        [SerializeField] private NetworkController network;
        [SerializeField] private TargetingController targeting;

        private VisualElement _hud, _playerFrame, _targetFrame, _playerHealthFill, _playerPower, _playerPowerFill;
        private VisualElement _stamina, _staminaFill;
        private VisualElement _targetHealthFill, _targetPower, _targetPowerFill, _playerAuras, _targetAuras;
        private VisualElement _playerCast, _playerCastFill, _targetCast, _targetCastFill, _actionBar, _xpFill, _tooltip, _deathPanel;
        private Label _playerName, _playerLevel, _playerHealthText, _playerPowerText, _targetName, _targetLevel, _targetHealthText;
        private Label _targetPowerText, _playerCastText, _targetCastText, _xpText, _errorText, _noticeText, _tooltipTitle, _tooltipMeta, _tooltipBody;
        private ChatPanel _chat;
        private WorldOverlay _overlay;
        private ItemTooltip _itemTooltip;
        private InventoryUi _inventory;
        private LootUi _loot;
        private VendorUi _vendor;
        private CraftingUi _crafting;
        /// <summary>A station's crafting window is open (scripted runs wait for it).</summary>
        public bool CraftingOpen => _crafting != null && _crafting.IsOpen;
        private QuestUi _quests;
        private MapUi _map;
        private SpellbookUi _spellbook;
        private DeveloperMenu _developer;
        private SpellDrag _spellDrag;
        /// <summary>The player's arrangement of the action bar; null until a character is in the world.</summary>
        private ActionBarLayout _layout;
        private PetBar _petBar;
        private PartyFrames _party;
        private HudLayoutEditor _layoutEditor;
        private RegionTracker _regions;
        private GameSounds _sounds;
        private Button _characterButton, _bagsButton, _questsButton, _spellsButton;
        private readonly Slot[] _slots = new Slot[SlotCount];
        private readonly List<AuraIcon> _playerAuraIcons = new List<AuraIcon>();
        private readonly List<AuraIcon> _targetAuraIcons = new List<AuraIcon>();
        private float _errorUntil;
        private float _noticeUntil;
        private bool _noticeBig;
        private float _playerCastFailedUntil;
        private bool _selfAurasDirty = true;
        private bool _targetAurasDirty = true;
        private EntityGuid _shownTarget;
        private int _lastLevel;
        private VisualElement _xpBar, _xpRested, _playerResting;
        private bool _statsSeen, _wasResting;
        private int _lastRested;
        private bool _subscribed;

        private GameClient Client => network.Client;
        public ChatPanel Chat => _chat;
        public QuestUi Quests => _quests;
        /// <summary>The developer GM menu (shown only to GM sessions).</summary>
        public DeveloperMenu DeveloperMenu => _developer;
        /// <summary>The minimap and world map (the developer menu picks teleport points on it).</summary>
        public MapUi Map => _map;
        /// <summary>The interface editor: move and resize the HUD frames (Esc menu, Edit interface).</summary>
        public HudLayoutEditor LayoutEditor => _layoutEditor;

        private void Awake()
        {
            if (network == null) network = GetComponent<NetworkController>();
            if (targeting == null) targeting = GetComponent<TargetingController>();
        }

        private void OnEnable()
        {
            var document = GetComponent<UIDocument>();
            UiPointer.Register(document);
            var r = document.rootVisualElement;
            Loc.Apply(r);
            _hud = r.Q("hud");
            // Only buttons, aura icons and the chat line take the mouse; the rest lets clicks through to the world.
            _hud.Query<VisualElement>().ForEach(e => e.pickingMode = PickingMode.Ignore);

            _playerFrame = r.Q("player-frame");
            _playerName = r.Q<Label>("player-name");
            _playerLevel = r.Q<Label>("player-level");
            _playerHealthFill = r.Q("player-health-fill");
            _playerHealthText = r.Q<Label>("player-health-text");
            _playerPower = r.Q("player-power");
            _playerPowerFill = r.Q("player-power-fill");
            _playerPowerText = r.Q<Label>("player-power-text");
            _stamina = r.Q("player-stamina");
            _staminaFill = r.Q("player-stamina-fill");
            _targetFrame = r.Q("target-frame");
            _targetName = r.Q<Label>("target-name");
            _targetLevel = r.Q<Label>("target-level");
            _targetHealthFill = r.Q("target-health-fill");
            _targetHealthText = r.Q<Label>("target-health-text");
            _targetPower = r.Q("target-power");
            _targetPowerFill = r.Q("target-power-fill");
            _targetPowerText = r.Q<Label>("target-power-text");
            _playerAuras = r.Q("player-auras");
            _targetAuras = r.Q("target-auras");
            _playerCast = r.Q("player-cast");
            _playerCastFill = r.Q("player-cast-fill");
            _playerCastText = r.Q<Label>("player-cast-text");
            _targetCast = r.Q("target-cast");
            _targetCastFill = r.Q("target-cast-fill");
            _targetCastText = r.Q<Label>("target-cast-text");
            _actionBar = r.Q("action-bar");
            _xpBar = r.Q("xp-bar");
            _xpFill = r.Q("xp-fill");
            _xpRested = r.Q("xp-rested");
            _xpText = r.Q<Label>("xp-text");
            _playerResting = r.Q("player-resting");
            _errorText = r.Q<Label>("error-text");
            _noticeText = r.Q<Label>("notice-text");
            _tooltip = r.Q("tooltip");
            _tooltipTitle = r.Q<Label>("tooltip-title");
            _tooltipMeta = r.Q<Label>("tooltip-meta");
            _tooltipBody = r.Q<Label>("tooltip-body");
            _deathPanel = r.Q("death-panel");
            _deathPanel.pickingMode = PickingMode.Position;
            var release = r.Q<Button>("release-button");
            release.pickingMode = PickingMode.Position;
            release.clicked += () => Client.ReleaseSpirit();

            var chatInput = r.Q<TextField>("chat-input");
            chatInput.pickingMode = PickingMode.Position;
            chatInput.Query<VisualElement>().ForEach(e => e.pickingMode = PickingMode.Position);
            _chat = new ChatPanel(r.Q("chat-log"), chatInput, (channel, target, text) => Client.SendChat(channel, target, text),
                (action, name) => Client.SendGroupCommand(action, name), () => Client.LastWhisperFrom);
            _overlay = new WorldOverlay(r.Q("nameplates"), r.Q("combat-text"));
            _overlay.Clicked += (guid, use) => targeting.Select(guid, use);
            BuildWindows();
            BuildActionBar();
            _petBar = new PetBar(_hud, () => Client, ShowTextTooltip, (id, anchor) => ShowTooltip(id, anchor, 1), HideTooltip, ShowError);
            _party = new PartyFrames(_hud, Layer("party-overlay"), () => Client, guid => targeting.Select(guid, use: false), name => _chat.OpenWhisper(name));
            BuildLayoutEditor(r);
            _regions = new RegionTracker(ShowNotice, ShowError);
            KeyBindings.Changed += RelabelKeys;
        }

        /// <summary>Key labels on the action bar and the micro menu follow the bindings.</summary>
        private void RelabelKeys()
        {
            for (int i = 0; i < SlotCount; i++) _slots[i].Key.text = KeyBindings.ShortcutText(KeyBindings.ActionButton(i));
            _characterButton.text = MicroText(Loc.T("micro.character"), GameAction.ToggleCharacter);
            _bagsButton.text = MicroText(Loc.T("micro.bags"), GameAction.ToggleBags);
            _questsButton.text = MicroText(Loc.T("micro.quests"), GameAction.ToggleQuestLog);
            _spellsButton.text = MicroText(Loc.T("micro.spellbook"), GameAction.ToggleSpellbook);
            _petBar?.RelabelKeys();
        }

        private static string MicroText(string name, GameAction action)
        {
            string key = KeyBindings.ShortcutText(action);
            return key.Length > 0 ? name + "\n(" + key + ")" : name;
        }

        /// <summary>Windows and the tracker in their own layer; tooltips and the cursor item above them.</summary>
        private void BuildWindows()
        {
            var windows = Layer("windows");
            var overlay = Layer("window-overlay");
            _itemTooltip = new ItemTooltip(overlay);
            _map = new MapUi(windows, Client, _itemTooltip);
            _map.AreaEntered += area => ShowNotice(area, small: true);
            _inventory = new InventoryUi(windows, overlay, Client, _itemTooltip, ShowError);
            _loot = new LootUi(windows, Client, _itemTooltip);
            _vendor = new VendorUi(windows, Client, _itemTooltip, _inventory);
            _crafting = new CraftingUi(windows, Client, _itemTooltip, _inventory);
            _quests = new QuestUi(windows, Client, _itemTooltip);
            _spellDrag = new SpellDrag(overlay, Client);
            _spellDrag.Dropped += OnSpellDropped;
            _spellbook = new SpellbookUi(windows, Client, _spellDrag, UseSpell, (id, anchor) => ShowTooltip(id, anchor, 1), HideTooltip);

            var menu = new VisualElement { pickingMode = PickingMode.Ignore };
            menu.AddToClassList("micro-menu");
            _characterButton = MicroButton(menu, MicroText(Loc.T("micro.character"), GameAction.ToggleCharacter), () => _inventory.ToggleCharacter());
            _spellsButton = MicroButton(menu, MicroText(Loc.T("micro.spellbook"), GameAction.ToggleSpellbook), () => _spellbook.Toggle());
            _bagsButton = MicroButton(menu, MicroText(Loc.T("micro.bags"), GameAction.ToggleBags), () => _inventory.ToggleBags());
            _questsButton = MicroButton(menu, MicroText(Loc.T("micro.quests"), GameAction.ToggleQuestLog), () => _quests.ToggleLog());
            windows.Add(menu);

            bool openDeveloper = network.Settings != null && System.Array.IndexOf(network.Settings.OpenWindows, "gm") >= 0;
            _developer = new DeveloperMenu(Layer("developer"), Client, openDeveloper);
            _developer.MapPickRequested += () => _map.BeginPick((x, z, go) => _developer.SetCoordinates(x, z, go));
        }

        /// <summary>
        /// Every frame the player may move and resize, under a stable id (the saved key: never rename one). The editor's
        /// layer comes last, above everything.
        /// </summary>
        private void BuildLayoutEditor(VisualElement r)
        {
            _layoutEditor = new HudLayoutEditor(_hud, Layer("layout-editor"), network.Settings?.HudLayout);
            _layoutEditor.Register("player", "layout.player", _playerFrame);
            _layoutEditor.Register("pet", "layout.pet", _petBar.FrameElement);
            _layoutEditor.Register("party", "layout.party", _party.Element);
            _layoutEditor.Register("target", "layout.target", _targetFrame);
            _layoutEditor.Register("buffs", "layout.auras", _playerAuras);
            _layoutEditor.Register("minimap", "layout.minimap", _hud.Q(className: "minimap-frame"));
            _layoutEditor.Register("tracker", "layout.tracker", _hud.Q(className: "quest-tracker"));
            _layoutEditor.Register("chat", "layout.chat", r.Q("chat"));
            _layoutEditor.Register("cast", "layout.cast", _playerCast);
            _layoutEditor.Register("petbar", "layout.petBar", _petBar.BarElement);
            _layoutEditor.Register("actionbar", "layout.actionBar", r.Q("bottom-bar"));
            _layoutEditor.Register("micro", "layout.microMenu", _hud.Q(className: "micro-menu"));
            // The windows that stay open for long too (shown while editing).
            _layoutEditor.Register("bags", "layout.bags", _inventory.BagsElement);
            _layoutEditor.Register("spellbook", "layout.spellbook", _spellbook.Element);
            _layoutEditor.Register("questlog", "layout.questLog", _quests.LogElement);
        }

        private VisualElement Layer(string name)
        {
            var layer = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            layer.AddToClassList("layer");
            _hud.Add(layer);
            return layer;
        }

        private static Button MicroButton(VisualElement menu, string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("micro-button");
            menu.Add(button);
            return button;
        }

        /// <summary>Shows the tooltip of an item in the open bags (scripted screenshot runs).</summary>
        public void ShowItemTooltip(uint itemId) => _inventory.ShowTooltipFor(itemId);
        public void MarkBag(int bagSlot) => _inventory.MarkBag(bagSlot);

        /// <summary>Opens a window by name (bags, character, questlog): used by scripted screenshot runs.</summary>
        public void OpenWindow(string name)
        {
            switch (name.Trim().ToLowerInvariant())
            {
                case "bags":
                    if (!_inventory.BagsOpen) _inventory.ToggleBags();
                    break;
                case "character":
                    if (!_inventory.CharacterOpen) _inventory.ToggleCharacter();
                    break;
                case "questlog":
                    if (!_quests.LogOpen) _quests.ToggleLog();
                    break;
                case "map":
                    if (!_map.WorldMapOpen) _map.ToggleWorldMap();
                    break;
                case "world":
                    if (!_map.WorldMapOpen) _map.ToggleWorldMap();
                    _map.ZoomOut();
                    break;
                case "spellbook":
                    if (!_spellbook.IsOpen) _spellbook.Toggle();
                    break;
                case "layout":
                    _layoutEditor.Begin();
                    break;
                case "chat":
                    _chat.Open();
                    break;
                case "reply":
                    if (string.IsNullOrEmpty(Client.LastWhisperFrom)) _chat.Open();
                    else _chat.OpenWhisper(Client.LastWhisperFrom);
                    break;
            }
        }

        private void Start()
        {
            var c = Client;
            c.GameDataReceived += RefreshActionBar;
            c.SpellbookChanged += RefreshActionBar;
            c.SpellFailed += OnSpellFailed;
            c.CombatEventReceived += OnCombatEvent;
            c.ChatReceived += OnChat;
            c.ExperienceReceived += OnExperience;
            c.AurasChanged += guid =>
            {
                if (guid == c.LocalGuid) _selfAurasDirty = true;
                if (guid == c.Target) _targetAurasDirty = true;
            };
            c.UnitChanged += OnUnitChanged;
            network.EnteredWorld += () =>
            {
                var mapInfo = FindAnyObjectByType<MapInfo>();
                _map.SetMap(mapInfo);
                _regions.OnEnteredMap(Client);
                // Every map has its own General channel (docs/Social): say which one the player is on now.
                if (mapInfo != null && !string.IsNullOrEmpty(mapInfo.mapName)) _chat.AddLine(Loc.T("chat.joinedGeneral", mapInfo.mapName), "channel-general");
            };
            network.LeftWorld += (_, _) => _regions.Reset();
            c.DiscoveriesChanged += id => _regions.OnDiscovered(id);
            _sounds = new GameSounds(Client, network.WorldView);
            c.EnteredWorld += _ =>
            {
                _lastLevel = 0;
                _statsSeen = false;
                _selfAurasDirty = _targetAurasDirty = true;
                CloseWindows();
                _layout = ActionBarLayout.Load(Preferences.GetActionBar(network.CharacterKey));
                RefreshActionBar();
            };
            c.InventoryChanged += () => _inventory.Refresh();
            c.StatsChanged += () =>
            {
                _inventory.Refresh();
                OnRestChanged();
            };
            c.MoneyChanged += OnMoneyChanged;
            c.ItemReceived += OnItemReceived;
            c.ActionFailed += (error, value) => ShowError(ActionErrorText(error, value));
            c.LootChanged += () => _loot.Refresh();
            c.GossipOpened += menu =>
            {
                _vendor.Close();
                _quests.ShowGossip(menu);
            };
            c.VendorOpened += wares =>
            {
                _quests.CloseDialog();
                _vendor.Open(wares);
            };
            c.CraftingOpened += station =>
            {
                _quests.CloseDialog();
                _crafting.Open(station);
            };
            c.QuestLogChanged += () => _quests.RefreshLog();
            c.QuestProgressed += OnQuestProgressed;
            c.QuestStateChanged += OnQuestStateChanged;
            c.QuestCompleted += OnQuestCompleted;
            c.GroupInviteChanged += (open, inviter) =>
            {
                _party.ShowInvite(open, inviter);
                if (open) _chat.AddLine(Loc.T("party.invited", inviter), "system");
            };
            c.GroupEventReceived += OnGroupEvent;
            _subscribed = true;
        }

        private void OnDisable()
        {
            InputGate.Typing = false;
            KeyBindings.Changed -= RelabelKeys;
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            if (!_subscribed) return;
            bool inWorld = network.InWorld;
            _hud.EnableInClassList("hidden", !inWorld || network.Settings != null && network.Settings.HideHud);
            if (!inWorld)
            {
                if (_chat.IsOpen) _chat.Close();
                _overlay.Clear();
                CloseWindows();
                _layoutEditor.End();
                return;
            }

            if (_lastLevel == 0) _lastLevel = Client.Self.Values.Level;
            UpdatePlayerFrame();
            _petBar.Update(Client.LocalTimeMs);
            _party.Update();
            UpdateTargetFrame();
            UpdateCastBars();
            UpdateActionBar();
            UpdateXp();
            UpdateAuras();
            UpdateTexts();
            _chat.Update();
            _deathPanel.EnableInClassList("hidden", !Client.Self.Values.IsDead);
            _inventory.Update(_hud.panel);
            _map.Update();
            var local = network.LocalPlayer;
            _developer.Update(local != null ? local.transform.position : (Vector3?)null);
            if (local != null) _regions.Update(Client, local.transform.position);
            _sounds.Update();
            _inventory.PlaceCharacter(_vendor.IsOpen || _loot.IsOpen || _quests.DialogOpen);
            _vendor.Update();
            _crafting.Update();
            _quests.Update();
            network.WorldView.SetConversationNpc(_quests.DialogOpen ? _quests.Npc : _vendor.Npc);
            _characterButton.EnableInClassList("active", _inventory.CharacterOpen);
            _bagsButton.EnableInClassList("active", _inventory.BagsOpen);
            _questsButton.EnableInClassList("active", _quests.LogOpen);
            _spellsButton.EnableInClassList("active", _spellbook.IsOpen);
            _layoutEditor.Update();
            HandleKeys();
        }

        private void CloseWindows()
        {
            _inventory.CloseAll();
            _loot.Close();
            _vendor.Close();
            _quests.CloseDialog();
            if (_quests.LogOpen) _quests.ToggleLog();
            _spellbook.Close();
            _map.Close();
            _itemTooltip.Hide();
            _developer?.Close();
        }

        private void LateUpdate()
        {
            if (!network.InWorld) return;
            _overlay.Update(Client, network.WorldView, Camera.main, _hud.panel);
        }

        private void HandleKeys()
        {
            if (InputGate.KeyboardBlocked) return;
            if (KeyBindings.WasPressed(GameAction.OpenChat) && !_chat.ClosedThisFrame)
            {
                _chat.Open();
                return;
            }
            if (KeyBindings.WasPressed(GameAction.ChatCommand))
            {
                _chat.Open("/");
                return;
            }
            if (KeyBindings.WasPressed(GameAction.ReplyWhisper))
            {
                if (string.IsNullOrEmpty(Client.LastWhisperFrom)) _chat.AddLine(Loc.T("chat.noReplyTarget"), "system");
                else _chat.OpenWhisper(Client.LastWhisperFrom);
                return;
            }
            if (KeyBindings.WasPressed(GameAction.ToggleBags)) _inventory.ToggleBags();
            if (KeyBindings.WasPressed(GameAction.ToggleCharacter)) _inventory.ToggleCharacter();
            if (KeyBindings.WasPressed(GameAction.ToggleQuestLog)) _quests.ToggleLog();
            if (KeyBindings.WasPressed(GameAction.ToggleSpellbook)) _spellbook.Toggle();
            if (KeyBindings.WasPressed(GameAction.ToggleMap)) _map.ToggleWorldMap();
            if (KeyBindings.WasPressed(GameAction.ToggleDeveloperMenu) && _developer.IsAvailable) _developer.Toggle();
            for (int i = 0; i < SlotCount; i++)
                if (KeyBindings.WasPressed(KeyBindings.ActionButton(i))) UseSlot(_slots[i]);
            _petBar.HandleKeys();
        }

        /// <summary>Esc: closes the chat line or clears the target. False if nothing was there (the menu may open).</summary>
        public bool HandleEscape()
        {
            if (_chat.IsOpen || _chat.ClosedThisFrame)
            {
                _chat.Close();
                return true;
            }
            if (_layoutEditor.IsEditing)
            {
                _layoutEditor.End();
                return true;
            }
            if (_developer.HandleEscapeFocus()) return true;
            if (_inventory.IsHolding) return _inventory.HandleEscape();
            if (_party.HandleEscape()) return true;
            if (_loot.IsOpen)
            {
                _loot.Close();
                return true;
            }
            if (_vendor.IsOpen)
            {
                _vendor.Close();
                return true;
            }
            if (_map.HandleEscape() || _quests.HandleEscape() || _spellbook.HandleEscape() || _inventory.HandleEscape()) return true;
            if (_developer.IsOpen)
            {
                _developer.Close();
                return true;
            }
            if (!Client.Target.IsEmpty)
            {
                Client.SetTarget(EntityGuid.Empty);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ frames

        private void UpdatePlayerFrame()
        {
            var v = Client.Self.Values;
            _playerName.text = Client.LocalName;
            _playerLevel.text = v.Level.ToString(CultureInfo.InvariantCulture);
            SetBar(_playerHealthFill, _playerHealthText, v.Health, v.MaxHealth, false);
            SetPower(_playerPower, _playerPowerFill, _playerPowerText, v);
            _playerFrame.EnableInClassList("combat", v.Has(UnitFlags.InCombat));
            _playerFrame.EnableInClassList("dead", v.IsDead);

            var stamina = network.LocalPlayer != null ? network.LocalPlayer.Stamina : null;
            if (stamina != null)
            {
                _staminaFill.style.width = Length.Percent(stamina.Fraction * 100f);
                _stamina.EnableInClassList("full", stamina.Value >= Stamina.Max);
                _stamina.EnableInClassList("low", !stamina.Sprinting && stamina.Value < Stamina.ToStart);
            }
        }

        private void UpdateTargetFrame()
        {
            var guid = Client.Target;
            if (guid != _shownTarget)
            {
                _shownTarget = guid;
                _targetAurasDirty = true;
            }
            if (guid.IsEmpty || !Client.TryGetUnit(guid, out var unit))
            {
                _targetFrame.AddToClassList("hidden");
                return;
            }
            _targetFrame.RemoveFromClassList("hidden");
            var v = unit.Values;
            var reaction = guid == Client.LocalGuid ? Reaction.Friendly : Client.GetReaction(guid);
            _targetFrame.EnableInClassList("hostile", reaction == Reaction.Hostile);
            _targetFrame.EnableInClassList("neutral", reaction == Reaction.Neutral);
            _targetFrame.EnableInClassList("friendly", reaction == Reaction.Friendly);
            _targetFrame.EnableInClassList("dead", v.IsDead);
            _targetFrame.EnableInClassList("combat", v.Has(UnitFlags.InCombat));
            _targetName.text = guid == Client.LocalGuid ? Client.LocalName
                : Client.World.TryGet(guid, out var entity) ? entity.Name : "";
            _targetLevel.text = v.Level.ToString(CultureInfo.InvariantCulture);
            // The level in its "con" color: how hard the target is for the player (the portrait keeps the reaction).
            _targetLevel.style.color = DifficultyColors.Of(Difficulty.OfCreature(v.Level, Client.Self.Values.Level));
            SetBar(_targetHealthFill, _targetHealthText, v.Health, v.MaxHealth, true);
            SetPower(_targetPower, _targetPowerFill, _targetPowerText, v);
        }

        private static void SetBar(VisualElement fill, Label text, int value, int max, bool percent)
        {
            float fraction = max > 0 ? Mathf.Clamp01((float)value / max) : 0f;
            fill.style.width = Length.Percent(fraction * 100f);
            text.text = max <= 0 ? "" : percent ? Mathf.CeilToInt(fraction * 100f) + "%" : value + " / " + max;
        }

        private static void SetPower(VisualElement bar, VisualElement fill, Label text, UnitValues v)
        {
            bar.style.display = v.MaxPower > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            bar.EnableInClassList("rage", v.PowerType == PowerType.Rage);
            bar.EnableInClassList("energy", v.PowerType == PowerType.Energy);
            SetBar(fill, text, v.Power, v.MaxPower, false);
        }

        // ------------------------------------------------------------------ cast bars

        private void UpdateCastBars()
        {
            double now = Client.LocalTimeMs;
            var cast = Client.Self.Cast;
            if (cast != null && Client.Data.TryGetSpell(cast.SpellId, out var spell))
            {
                _playerCast.RemoveFromClassList("hidden");
                _playerCast.RemoveFromClassList("failed");
                _playerCastFill.style.width = Length.Percent(cast.Progress(now) * 100f);
                double left = System.Math.Max(0, cast.EndLocalMs - now) / 1000.0;
                _playerCastText.text = spell.Name + "  " + left.ToString("0.0", CultureInfo.InvariantCulture);
            }
            else if (Time.time > _playerCastFailedUntil)
            {
                _playerCast.AddToClassList("hidden");
            }

            UnitState target = null;
            if (!Client.Target.IsEmpty && Client.Target != Client.LocalGuid) Client.TryGetUnit(Client.Target, out target);
            var tcast = target?.Cast;
            if (tcast != null && Client.Data.TryGetSpell(tcast.SpellId, out var tspell))
            {
                _targetCast.RemoveFromClassList("hidden");
                _targetCastFill.style.width = Length.Percent(tcast.Progress(now) * 100f);
                _targetCastText.text = tspell.Name;
            }
            else
            {
                _targetCast.AddToClassList("hidden");
            }
        }

        // ------------------------------------------------------------------ action bar

        /// <summary>Two rows of buttons: slots 0-11 at the bottom (keys 1 to =), 12-23 in the row above.</summary>
        private void BuildActionBar()
        {
            _actionBar.Clear();
            var rows = new VisualElement[SlotCount / ActionBarLayout.RowLength];
            for (int r = rows.Length - 1; r >= 0; r--)
            {
                rows[r] = new VisualElement { pickingMode = PickingMode.Ignore };
                rows[r].AddToClassList("action-row");
                _actionBar.Add(rows[r]);
            }
            for (int i = 0; i < SlotCount; i++)
            {
                var root = new VisualElement { pickingMode = PickingMode.Position };
                root.AddToClassList("action-button");
                root.AddToClassList("empty");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("icon");
                icon.Add(new Label { pickingMode = PickingMode.Ignore });
                icon.Q<Label>().AddToClassList("icon-letters");
                var shade = new VisualElement { pickingMode = PickingMode.Ignore };
                shade.AddToClassList("cooldown-shade");
                var cooldown = new Label { pickingMode = PickingMode.Ignore };
                cooldown.AddToClassList("cooldown-text");
                var key = new Label(KeyBindings.ShortcutText(KeyBindings.ActionButton(i))) { pickingMode = PickingMode.Ignore };
                key.AddToClassList("action-key");
                foreach (var ring in new[] { "glow-outer", "glow-inner" })
                {
                    var glow = new VisualElement { pickingMode = PickingMode.Ignore };
                    glow.AddToClassList(ring);
                    root.Add(glow);
                }
                var count = new Label { pickingMode = PickingMode.Ignore };
                count.AddToClassList("action-count");
                root.Add(icon);
                root.Add(shade);
                root.Add(cooldown);
                root.Add(key);
                root.Add(count);
                var slot = new Slot { Root = root, Icon = icon, Shade = shade, Cooldown = cooldown, Key = key, Count = count, Index = i };
                // Click to use; Shift-drag onto another slot to swap, or off the bar to take it off.
                _spellDrag.Attach(root, () => slot.SpellId != 0 ? slot.SpellId : slot.ItemId, i, () => UseSlot(slot), shiftToDrag: true,
                    ghost: _ => slot.ItemId != 0 ? ItemIcons.Create(Client.Data.GetItem(slot.ItemId)) : SpellIcons.Create(Client.Data.GetSpell(slot.SpellId)));
                // An item picked up in the bags goes onto the button: clicked onto it, or dragged and let go over it.
                root.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0 && PlaceHeldItem(slot.Index)) e.StopImmediatePropagation();
                }, TrickleDown.TrickleDown);
                root.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (e.button == 0) PlaceHeldItem(slot.Index);
                });
                root.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (slot.ItemId != 0 && Client.Data.TryGetItem(slot.ItemId, out var item))
                        _itemTooltip.Show(item, Client.Inventory.Count(slot.ItemId), root, Client, compare: false);
                    else ShowTooltip(slot.SpellId, root, 0);
                });
                root.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    HideTooltip();
                    _itemTooltip.Hide();
                });
                _slots[i] = slot;
                rows[i / ActionBarLayout.RowLength].Add(root);
            }
        }

        /// <summary>Puts an item onto a button, as if dragged there from the bags (scripted checks: -baritems).</summary>
        public void PutItemOnBar(int index, uint itemId)
        {
            if (_layout == null) return;
            _layout.SetItem(index, itemId);
            SaveLayout();
            RefreshActionBar();
        }

        /// <summary>Puts the item on the cursor (picked up in the bags) into a slot. False if no item was held.</summary>
        private bool PlaceHeldItem(int index)
        {
            if (_layout == null || !_inventory.IsHolding) return false;
            if (!_inventory.TryTakeHeld(out uint itemId)) return true;
            if (!Client.Data.TryGetItem(itemId, out var item) || item.UseSpell == 0)
            {
                ShowError(Loc.T("error.notForActionBar"));
                return true;
            }
            PutItemOnBar(index, itemId);
            return true;
        }

        /// <summary>
        /// Shows the player's arrangement. Spells learned since it was saved go into the first empty slots (auto-attack
        /// first, then in the order they are learned); slots with a spell the character does not know show empty.
        /// </summary>
        private void RefreshActionBar()
        {
            if (_layout == null) return;
            var known = SpellbookUi.KnownInOrder(Client);
            var ids = new List<uint>(known.Count);
            foreach (var spell in known) ids.Add(spell.Id);
            if (_layout.AddNew(ids)) SaveLayout();
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = _slots[i];
                uint id = _layout[i];
                var spell = id != 0 && Client.KnownSpells.Contains(id) ? Client.Data.GetSpell(id) : null;
                var item = _layout.ItemAt(i) != 0 ? Client.Data.GetItem(_layout.ItemAt(i)) : null;
                slot.SpellId = spell?.Id ?? 0;
                slot.ItemId = item?.Id ?? 0;
                slot.Root.EnableInClassList("empty", spell == null && item == null);
                if (spell != null) SpellIcons.Apply(slot.Icon, spell);
                else if (item != null) ItemIcons.Apply(slot.Icon, item);
            }
        }

        /// <summary>A spell let go of: onto a slot it goes there (two slots swap), off the bar it leaves the bar.</summary>
        private void OnSpellDropped(uint spellId, int fromSlot, Vector2 position)
        {
            if (_layout == null) return;
            int target = -1;
            for (int i = 0; i < SlotCount; i++)
                if (_slots[i].Root.worldBound.Contains(position)) target = i;
            if (target >= 0)
            {
                if (fromSlot >= 0) _layout.Swap(fromSlot, target);
                else _layout.Set(target, spellId);
            }
            else if (fromSlot >= 0 && !_actionBar.worldBound.Contains(position)) _layout.Clear(fromSlot);
            else return;
            SaveLayout();
            RefreshActionBar();
            HideTooltip();
        }

        private void SaveLayout() => Preferences.SetActionBar(network.CharacterKey, _layout.Save());

        private void UpdateActionBar()
        {
            var self = Client.Self;
            foreach (var slot in _slots)
            {
                if (slot.ItemId != 0)
                {
                    UpdateItemSlot(slot);
                    continue;
                }
                slot.Count.text = "";
                if (slot.SpellId == 0 || !Client.Data.TryGetSpell(slot.SpellId, out var spell))
                {
                    slot.Shade.style.display = DisplayStyle.None;
                    slot.Cooldown.text = "";
                    slot.Root.EnableInClassList("ready", false);
                    slot.Root.EnableInClassList("busy", false);
                    continue;
                }
                double remaining = 0, duration = 0;
                bool global = false;
                if (Client.TryGetCooldown(spell.Id, out var cdLeft, out var cdTotal))
                {
                    remaining = cdLeft;
                    duration = cdTotal;
                }
                if (spell.GcdMs > 0 && !spell.IsAutoAttack && Client.GcdRemainingMs > remaining)
                {
                    remaining = Client.GcdRemainingMs;
                    duration = Client.GcdDurationMs;
                    global = true;
                }
                // The shade has a bright top edge, so it is hidden (not just zero high) when nothing is cooling down.
                slot.Shade.style.display = remaining > 0 && duration > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                slot.Shade.style.height = Length.Percent(duration > 0 ? (float)(remaining / duration) * 100f : 0f);
                // The global cooldown is a light sweep on every button; a spell's own cooldown is dark and counts down.
                slot.Shade.EnableInClassList("global", global);
                slot.Cooldown.text = !global && remaining > 0 ? Seconds(remaining) : "";
                slot.Root.EnableInClassList("counting", slot.Cooldown.text.Length > 0);

                bool unusable = spell.Cost > 0 && (self.Values.PowerType != spell.PowerType || self.Values.Power < spell.Cost);
                slot.Root.EnableInClassList("unusable", unusable || self.Values.IsDead);
                bool outOfRange = spell.Target == SpellTarget.Enemy && !Client.Target.IsEmpty && Client.CheckCast(spell.Id, Client.Target) == CastResult.OutOfRange;
                slot.Root.EnableInClassList("out-of-range", outOfRange);
                bool active = spell.IsAutoAttack ? self.Values.Has(UnitFlags.AutoAttacking) : self.Cast != null && self.Cast.SpellId == spell.Id;
                slot.Root.EnableInClassList("active", active);
                // Orange glow while busy (cooling down, global cooldown or casting), green when usable right now.
                bool busy = !spell.IsAutoAttack && (remaining > 0 || self.Cast != null);
                bool ready = !spell.IsAutoAttack && !busy && Client.CheckCast(spell.Id, Client.Target) == CastResult.Success;
                slot.Root.EnableInClassList("busy", busy);
                slot.Root.EnableInClassList("ready", ready);
            }
        }

        /// <summary>
        /// A button holding an item: how many are left (grayed out at none), and the cooldown of its use spell (the
        /// global cooldown too, if the spell triggers it).
        /// </summary>
        private void UpdateItemSlot(Slot slot)
        {
            int count = Client.Inventory.Count(slot.ItemId);
            slot.Count.text = count.ToString(CultureInfo.InvariantCulture);
            double remaining = 0, duration = 0;
            bool global = false;
            if (Client.Data.TryGetItem(slot.ItemId, out var item) && item.UseSpell != 0)
            {
                if (Client.TryGetCooldown(item.UseSpell, out var left, out var total))
                {
                    remaining = left;
                    duration = total;
                }
                if (Client.Data.TryGetSpell(item.UseSpell, out var use) && use.GcdMs > 0 && Client.GcdRemainingMs > remaining)
                {
                    remaining = Client.GcdRemainingMs;
                    duration = Client.GcdDurationMs;
                    global = true;
                }
            }
            slot.Shade.style.display = remaining > 0 && duration > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            slot.Shade.style.height = Length.Percent(duration > 0 ? (float)(remaining / duration) * 100f : 0f);
            slot.Shade.EnableInClassList("global", global);
            slot.Cooldown.text = !global && remaining > 0 ? Seconds(remaining) : "";
            slot.Root.EnableInClassList("counting", slot.Cooldown.text.Length > 0);
            slot.Root.EnableInClassList("unusable", count == 0 || Client.Self.Values.IsDead);
            slot.Root.EnableInClassList("out-of-range", false);
            slot.Root.EnableInClassList("active", false);
            slot.Root.EnableInClassList("busy", remaining > 0);
            slot.Root.EnableInClassList("ready", false);
        }

        /// <summary>Presses an action bar button (0-23) as its key would (scripted checks: -pressbar).</summary>
        public void PressButton(int index)
        {
            if (index >= 0 && index < SlotCount) UseSlot(_slots[index]);
        }

        /// <summary>A button press: its spell, or its item.</summary>
        private void UseSlot(Slot slot)
        {
            if (slot.ItemId != 0) UseItem(slot.ItemId);
            else UseSpell(slot.SpellId);
        }

        /// <summary>
        /// Uses the first stack of an item in the bags (the server checks the rest). A use spell for friends goes to a
        /// friendly target, else to oneself; one against enemies goes to the target.
        /// </summary>
        private void UseItem(uint itemId)
        {
            if (!Client.Inventory.TryFindInBags(itemId, out var pos))
            {
                ShowError(Loc.T("error.noneLeft"));
                return;
            }
            var target = Client.Target.IsEmpty ? Client.LocalGuid : Client.Target;
            if (Client.Data.TryGetItem(itemId, out var item) && Client.Data.TryGetSpell(item.UseSpell, out var spell))
            {
                bool friendlyTarget = !Client.Target.IsEmpty && Client.GetReaction(Client.Target) == Reaction.Friendly;
                target = spell.Target == SpellTarget.Enemy ? Client.Target
                    : spell.Target == SpellTarget.Friend && friendlyTarget ? Client.Target : Client.LocalGuid;
            }
            Client.UseItem(pos, target);
        }

        /// <summary>Uses a spell the way a key press does: checks what the client can, then asks the server.</summary>
        public void UseSpell(uint spellId)
        {
            if (spellId == 0 || !Client.Data.TryGetSpell(spellId, out var spell)) return;
            var self = Client.Self.Values;
            var target = Client.Target;

            if (spell.IsAutoAttack)
            {
                if (self.Has(UnitFlags.AutoAttacking))
                {
                    Client.StopAttack();
                    return;
                }
                if (target.IsEmpty) ShowError(CastResult.NoTarget);
                else if (!Client.CanAttack(target)) ShowError(CastResult.InvalidTarget);
                else Client.CastSpell(spellId, target);
                return;
            }

            switch (spell.Target)
            {
                case SpellTarget.Self:
                case SpellTarget.None:
                    target = Client.LocalGuid;
                    break;
                case SpellTarget.Friend:
                    if (target.IsEmpty || Client.GetReaction(target) != Reaction.Friendly) target = Client.LocalGuid;
                    break;
            }

            var result = Client.CheckCast(spellId, target);
            if (result == CastResult.Success && spell.CastTimeMs > 0 && Client.LocalMovement.IsMoving) result = CastResult.Moving;
            if (result != CastResult.Success)
            {
                ShowError(result);
                return;
            }
            Client.CastSpell(spellId, target);
            // Melee abilities start swinging too, like in classic MMOs.
            if (spell.Target == SpellTarget.Enemy && spell.MaxRange <= GameConstants.MeleeRange && !self.Has(UnitFlags.AutoAttacking))
                targeting.Attack(target);
        }

        // ------------------------------------------------------------------ auras

        private void UpdateAuras()
        {
            if (_selfAurasDirty)
            {
                _selfAurasDirty = false;
                RebuildAuras(_playerAuras, _playerAuraIcons, Client.Self, ownBuffs: true);
            }
            if (_targetAurasDirty)
            {
                _targetAurasDirty = false;
                UnitState target = null;
                if (!Client.Target.IsEmpty) Client.TryGetUnit(Client.Target, out target);
                RebuildAuras(_targetAuras, _targetAuraIcons, target, ownBuffs: false);
            }
            UpdateAuraTimes(_playerAuraIcons, Client.Self);
            if (!Client.Target.IsEmpty && Client.TryGetUnit(Client.Target, out var t)) UpdateAuraTimes(_targetAuraIcons, t);
        }

        private void RebuildAuras(VisualElement container, List<AuraIcon> icons, UnitState unit, bool ownBuffs)
        {
            container.Clear();
            icons.Clear();
            if (unit == null) return;
            foreach (var aura in unit.Auras)
            {
                var spell = Client.Data.GetSpell(aura.SpellId);
                var root = new VisualElement { pickingMode = PickingMode.Position };
                root.AddToClassList("aura");
                bool harmful = spell != null && spell.Has(SpellFlags.HarmfulAura);
                root.EnableInClassList("harmful", harmful);
                var icon = spell != null ? SpellIcons.Create(spell) : new VisualElement();
                var time = new Label { pickingMode = PickingMode.Ignore };
                time.AddToClassList("aura-time");
                var stacks = new Label(aura.Stacks > 1 ? aura.Stacks.ToString(CultureInfo.InvariantCulture) : "") { pickingMode = PickingMode.Ignore };
                stacks.AddToClassList("aura-stacks");
                root.Add(icon);
                root.Add(stacks);
                root.Add(time);
                uint spellId = aura.SpellId;
                root.RegisterCallback<PointerEnterEvent>(_ => ShowTooltip(spellId, root, 1));
                root.RegisterCallback<PointerLeaveEvent>(_ => HideTooltip());
                if (ownBuffs && !harmful)
                {
                    root.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button == 1) Client.CancelAura(spellId);
                    });
                }
                container.Add(root);
                icons.Add(new AuraIcon { Root = root, Time = time, Stacks = stacks, Icon = icon });
            }
        }

        private void UpdateAuraTimes(List<AuraIcon> icons, UnitState unit)
        {
            double now = Client.LocalTimeMs;
            for (int i = 0; i < icons.Count && i < unit.Auras.Count; i++)
                icons[i].Time.text = unit.Auras[i].IsPermanent ? "" : Seconds(unit.Auras[i].RemainingMs(now));
        }

        // ------------------------------------------------------------------ experience

        private void UpdateXp()
        {
            int level = Client.Self.Values.Level;
            int needed = Client.Data.XpToNext(level);
            int xp = Client.Stats.Xp;
            int rested = needed > 0 ? Client.Stats.RestedXp : 0;
            float filled = needed > 0 ? Mathf.Clamp01((float)xp / needed) : 1f;
            _xpFill.style.width = Length.Percent(filled * 100f);
            // Rested: a blue bar, and a darker stretch up to where the double experience ends (or the bar's end).
            _xpBar.EnableInClassList("rested", rested > 0);
            _xpRested.style.left = Length.Percent(filled * 100f);
            _xpRested.style.width = Length.Percent(rested > 0 ? Mathf.Min(1f - filled, (float)rested / needed) * 100f : 0f);
            _xpText.text = needed <= 0 ? Loc.T("hud.xpMax", level)
                : rested > 0 ? Loc.T("hud.xpRested", level, xp, needed, rested)
                : Loc.T("hud.xp", level, xp, needed);
            _playerResting.EnableInClassList("hidden", !Client.Stats.Resting);
        }

        /// <summary>Tells the player when resting begins and when the rested bonus runs out (not when entering the world).</summary>
        private void OnRestChanged()
        {
            var stats = Client.Stats;
            if (_statsSeen)
            {
                if (stats.Resting && !_wasResting) _chat.AddLine(Loc.T("chat.resting"), "system");
                if (stats.RestedXp == 0 && _lastRested > 0 && Client.Data.XpToNext(Client.Self.Values.Level) > 0) _chat.AddLine(Loc.T("chat.restedGone"), "system");
            }
            _statsSeen = true;
            _wasResting = stats.Resting;
            _lastRested = stats.RestedXp;
        }

        // ------------------------------------------------------------------ events

        private void OnUnitChanged(EntityGuid guid, UnitFieldMask mask)
        {
            if (guid != Client.LocalGuid || (mask & UnitFieldMask.Level) == 0) return;
            int level = Client.Self.Values.Level;
            if (_lastLevel > 0 && level > _lastLevel) ShowNotice(Loc.T("hud.levelUp", level));
            _lastLevel = level;
        }

        private void OnSpellFailed(SpellFailed failed)
        {
            if (failed.Caster != Client.LocalGuid) return;
            if (failed.Result == CastResult.Interrupted || failed.Result == CastResult.Stunned)
            {
                _playerCast.RemoveFromClassList("hidden");
                _playerCast.AddToClassList("failed");
                _playerCastFill.style.width = Length.Percent(100f);
                _playerCastText.text = Loc.T("cast.interrupted");
                _playerCastFailedUntil = Time.time + 0.6f;
            }
            if (failed.Result != CastResult.Cancelled && failed.Result != CastResult.Success) ShowError(failed.Result);
        }

        private void OnCombatEvent(CombatEvent e)
        {
            var world = network.WorldView;
            bool heal = e.Has(CombatFlags.Heal);
            if (!heal && e.Amount > 0 && world.TryGetView(e.Target, out var hitView)) hitView.PlayHit();
            if (!heal && world.TryGetView(e.Source, out var sourceView) && (e.SpellId == 0 || IsMeleeSpell(e.SpellId))) sourceView.PlayLunge();

            var me = Client.LocalGuid;
            bool mine = e.Source == me;
            bool atMe = e.Target == me;
            if (!mine && !atMe) return;
            var anchor = atMe ? me : e.Target;

            string text;
            string css;
            if (e.Has(CombatFlags.Miss)) { text = Loc.T("combat.miss"); css = "miss"; }
            else if (e.Has(CombatFlags.Dodge)) { text = Loc.T("combat.dodge"); css = "miss"; }
            else if (e.Has(CombatFlags.Parry)) { text = Loc.T("combat.parry"); css = "miss"; }
            else if (e.Has(CombatFlags.Evade)) { text = Loc.T("combat.evade"); css = "miss"; }
            else if (e.Has(CombatFlags.Immune)) { text = Loc.T("combat.immune"); css = "miss"; }
            else if (heal)
            {
                text = "+" + e.Amount;
                css = "heal";
            }
            else
            {
                text = e.Amount > 0 ? e.Amount.ToString(CultureInfo.InvariantCulture) : Loc.T("combat.absorbed");
                if (e.Absorbed > 0 && e.Amount > 0) text += " (" + e.Absorbed + " absorbed)";
                css = atMe ? "taken" : e.SpellId != 0 ? "spell" : null;
            }
            if (e.Has(CombatFlags.Crit)) css = css == null ? "crit" : css + " crit";
            _overlay.Show(anchor, text, css);
        }

        private bool IsMeleeSpell(uint spellId) => Client.Data.TryGetSpell(spellId, out var s) && SpellEffects.IsMelee(s);

        private void OnExperience(int amount, int restedBonus, EntityGuid victim)
        {
            _overlay.Show(Client.LocalGuid, "+" + amount + " XP", "xp");
            string from = !victim.IsEmpty && Client.World.TryGet(victim, out var entity) ? Loc.T("chat.xpFrom", entity.Name) : "";
            _chat.AddLine(restedBonus > 0 ? Loc.T("chat.xpGainedRested", amount, from, restedBonus) : Loc.T("chat.xpGained", amount, from), "combat");
        }

        // ------------------------------------------------------------------ items and quests

        private void OnMoneyChanged(long delta, ReceiveSource source)
        {
            _inventory.Refresh();
            if (delta <= 0 || source == ReceiveSource.Quest) return;
            string money = Money.Format(delta);
            _chat.AddLine(Loc.T(source == ReceiveSource.Loot ? "chat.lootMoney" : "chat.receiveMoney", money), "loot");
        }

        private void OnItemReceived(ItemReceived received)
        {
            string item = ItemTooltip.Describe(Client.Data, received.ItemId, received.Count);
            switch (received.Source)
            {
                case ReceiveSource.Loot: _chat.AddLine(Loc.T("chat.receiveLoot", item), "loot"); break;
                case ReceiveSource.Vendor: _chat.AddLine(Loc.T("chat.purchase", item), "loot"); break;
                case ReceiveSource.Created: _chat.AddLine(Loc.T("chat.created", item), "loot"); break;
                default: _chat.AddLine(Loc.T("chat.receiveItem", item), "loot"); break;
            }
        }

        private void OnQuestProgressed(uint questId, int objective, int count)
        {
            var quest = Client.Data.GetQuest(questId);
            if (quest == null || objective >= quest.ObjectiveList.Count) return;
            var text = QuestUi.ObjectiveLine(quest.ObjectiveList[objective], count);
            _chat.AddLine(text, "quest");
            ShowNotice(text, small: true);
        }

        private void OnQuestStateChanged(uint questId, QuestLogState state)
        {
            var quest = Client.Data.GetQuest(questId);
            if (quest == null) return;
            switch (state)
            {
                case QuestLogState.Active:
                    if (Client.Quests.Find(questId) != null) _chat.AddLine(Loc.T("chat.questAccepted", quest.Title), "quest");
                    break;
                case QuestLogState.Complete:
                    _chat.AddLine(Loc.T("quest.completeSuffix", quest.Title), "quest");
                    ShowNotice(Loc.T("quest.completeSuffix", quest.Title), small: true);
                    break;
                case QuestLogState.Removed:
                    if (Client.TakeAbandoned(questId)) _chat.AddLine(Loc.T("chat.questAbandoned", quest.Title), "quest");
                    break;
            }
        }

        private void OnQuestCompleted(QuestCompleted completed)
        {
            var quest = Client.Data.GetQuest(completed.QuestId);
            _chat.AddLine(Loc.T("chat.questCompleted", quest != null ? quest.Title : Loc.T("quest.generic")), "quest");
            if (completed.Xp > 0) _chat.AddLine(Loc.T("chat.experienceGained", completed.Xp), "quest");
            if (completed.Money > 0) _chat.AddLine(Loc.T("chat.received", Money.Format(completed.Money)), "quest");
        }

        private static string ActionErrorText(ActionError error, int value)
        {
            switch (error)
            {
                case ActionError.InventoryFull: return Loc.T("error.inventoryFull");
                case ActionError.ItemNotFound: return Loc.T("error.itemNotFound");
                case ActionError.CantEquipThere: return Loc.T("error.cantEquipThere");
                case ActionError.LevelTooLow: return Loc.T("error.levelTooLow", value);
                case ActionError.WrongClass: return Loc.T("error.wrongClass");
                case ActionError.BagNotEmpty: return Loc.T("error.bagNotEmpty");
                case ActionError.BagInItself: return Loc.T("error.bagInItself");
                case ActionError.NotABag: return Loc.T("error.notABag");
                case ActionError.NotEnoughMoney: return Loc.T("error.notEnoughMoney");
                case ActionError.CantSellItem: return Loc.T("error.cantSellItem");
                case ActionError.TooFarAway: return Loc.T("error.tooFarAway");
                case ActionError.NotNeeded: return Loc.T("error.notNeeded");
                case ActionError.NotUsable: return Loc.T("error.notUsable");
                case ActionError.TwoHandEquipped: return Loc.T("error.twoHandEquipped");
                case ActionError.LootNotYours: return Loc.T("error.lootNotYours");
                case ActionError.LootBusy: return Loc.T("error.lootBusy");
                case ActionError.QuestLogFull: return Loc.T("error.questLogFull");
                case ActionError.QuestNotAvailable: return Loc.T("error.questNotAvailable");
                case ActionError.QuestNotComplete: return Loc.T("error.questNotComplete");
                case ActionError.ChooseReward: return Loc.T("error.chooseReward");
                case ActionError.CantInteract: return Loc.T("error.cantInteract");
                case ActionError.NoRoomForReward: return Loc.T("error.noRoomForReward");
                case ActionError.CantDestroyItem: return Loc.T("error.cantDestroyItem");
                case ActionError.NoPet: return Loc.T("error.noPet");
                case ActionError.InvalidPetTarget: return Loc.T("error.invalidPetTarget");
                default: return Loc.T("error.default");
            }
        }

        private void OnChat(ChatMessage message)
        {
            switch (message.Channel)
            {
                case ChatChannel.Error:
                    ShowError(message.Text);
                    break;
                case ChatChannel.Say:
                    _chat.AddLine(Loc.T("chat.says", message.SenderName, message.Text), "channel-say");
                    break;
                case ChatChannel.Yell:
                    _chat.AddLine(Loc.T("chat.yells", message.SenderName, message.Text), "channel-yell");
                    break;
                case ChatChannel.Emote:
                    _chat.AddLine(Loc.T("chat.emote", message.SenderName, message.Text), "channel-emote");
                    break;
                case ChatChannel.General:
                    _chat.AddLine(Loc.T("chat.general", message.SenderName, message.Text), "channel-general");
                    break;
                case ChatChannel.Party:
                    _chat.AddLine(Loc.T("chat.party", message.SenderName, message.Text), "channel-party");
                    break;
                case ChatChannel.Whisper:
                    _chat.AddLine(Loc.T("chat.whispers", message.SenderName, message.Text), "channel-whisper");
                    break;
                case ChatChannel.WhisperInform:
                    _chat.AddLine(Loc.T("chat.whisperTo", message.SenderName, message.Text), "channel-whisper");
                    break;
                case ChatChannel.PlayerNotFound:
                    _chat.AddLine(Loc.T("chat.playerNotFound", message.SenderName), "system");
                    break;
                default:
                    _chat.AddLine(message.Text, "system");
                    break;
            }
        }

        /// <summary>Group news and refusals as system lines (docs/Social); refusals of the player's own requests also as errors.</summary>
        private void OnGroupEvent(GroupEvent e, string name)
        {
            string key;
            bool refusal = false;
            switch (e)
            {
                case GroupEvent.Invited: key = "group.invited"; break;
                case GroupEvent.InviteDeclined: key = "group.declined"; break;
                case GroupEvent.InviteExpired: key = "group.inviteExpired"; break;
                case GroupEvent.Joined: key = "group.joined"; break;
                case GroupEvent.YouJoined: key = "group.youJoined"; break;
                case GroupEvent.Left: key = "group.left"; break;
                case GroupEvent.YouLeft: key = "group.youLeft"; break;
                case GroupEvent.Removed: key = "group.removed"; break;
                case GroupEvent.YouWereRemoved: key = "group.youWereRemoved"; break;
                case GroupEvent.LeaderChanged: key = name == Client.LocalName ? "group.youLead" : "group.leaderChanged"; break;
                case GroupEvent.Disbanded: key = "group.disbanded"; break;
                case GroupEvent.AlreadyInGroup: key = "group.alreadyInGroup"; refusal = true; break;
                case GroupEvent.AlreadyInvited: key = "group.alreadyInvited"; refusal = true; break;
                case GroupEvent.PlayerNotFound: key = string.IsNullOrEmpty(name) ? "group.whom" : "chat.playerNotFound"; refusal = true; break;
                case GroupEvent.GroupFull: key = "group.full"; refusal = true; break;
                case GroupEvent.NotLeader: key = "group.notLeader"; refusal = true; break;
                case GroupEvent.NotInGroup: key = "group.notInGroup"; refusal = true; break;
                case GroupEvent.InviteSelf: key = "group.inviteSelf"; refusal = true; break;
                case GroupEvent.NotInYourGroup: key = "group.notInYourGroup"; refusal = true; break;
                default: return;
            }
            string text = Loc.T(key, name ?? "");
            _chat.AddLine(text, "system");
            if (refusal) ShowError(text);
        }

        // ------------------------------------------------------------------ texts and tooltips

        public void ShowError(CastResult result)
        {
            var text = ErrorText(result);
            if (text != null) ShowError(text);
        }

        public void ShowError(string text)
        {
            _sounds?.Error();
            _errorText.text = text;
            _errorUntil = Time.time + ErrorSeconds;
        }

        private void ShowNotice(string text, bool small = false)
        {
            // A small line (an area's name, a road) never hides a big one still showing (a region, a level up).
            if (small && _noticeBig && Time.time < _noticeUntil - 1f) return;
            _noticeBig = !small;
            _noticeText.text = text;
            _noticeText.EnableInClassList("small", small);
            _noticeUntil = Time.time + NoticeSeconds;
        }

        private void UpdateTexts()
        {
            float now = Time.time;
            _errorText.style.opacity = Mathf.Clamp01((_errorUntil - now) / 0.5f);
            _noticeText.style.opacity = Mathf.Clamp01((_noticeUntil - now) / 0.8f);
        }

        private string ErrorText(CastResult result)
        {
            switch (result)
            {
                case CastResult.Interrupted: return Loc.T("cast.interrupted");
                case CastResult.NotKnown: return Loc.T("cast.notKnown");
                case CastResult.OnCooldown: return Loc.T("cast.onCooldown");
                case CastResult.NotReady: return Loc.T("cast.notReady");
                case CastResult.NoPower:
                    return Loc.T(Client.Self.Values.PowerType == PowerType.Rage ? "cast.noRage"
                        : Client.Self.Values.PowerType == PowerType.Energy ? "cast.noEnergy" : "cast.noMana");
                case CastResult.NoTarget: return Loc.T("cast.noTarget");
                case CastResult.InvalidTarget: return Loc.T("cast.invalidTarget");
                case CastResult.OutOfRange: return Loc.T("cast.outOfRange");
                case CastResult.TooClose: return Loc.T("cast.tooClose");
                case CastResult.NotInLineOfSight: return Loc.T("cast.notInLineOfSight");
                case CastResult.NotFacing: return Loc.T("cast.notFacing");
                case CastResult.Moving: return Loc.T("cast.moving");
                case CastResult.CasterDead: return Loc.T("cast.casterDead");
                case CastResult.Stunned: return Loc.T("cast.stunned");
                case CastResult.AlreadyCasting: return Loc.T("cast.alreadyCasting");
                case CastResult.TargetDead: return Loc.T("cast.targetDead");
                case CastResult.InCombat: return Loc.T("cast.inCombat");
                case CastResult.NoPet: return Loc.T("cast.noPet");
                case CastResult.MissingReagents: return Loc.T("cast.missingReagents");
                case CastResult.NoRoom: return Loc.T("cast.noRoom");
                default: return null;
            }
        }

        private void ShowTooltip(uint spellId, VisualElement anchor, int placement)
        {
            if (spellId == 0 || !Client.Data.TryGetSpell(spellId, out var spell)) return;
            _tooltipTitle.text = spell.Name;
            var meta = new List<string>();
            if (spell.Cost > 0) meta.Add(spell.Cost + " " + spell.PowerType.ToString().ToLowerInvariant());
            meta.Add(spell.IsAutoAttack ? Loc.T("spell.melee") : spell.CastTimeMs > 0 ? Loc.T("spell.castTime", (spell.CastTimeMs / 1000f).ToString("0.#", CultureInfo.InvariantCulture)) : Loc.T("spell.instant"));
            if (spell.MaxRange > GameConstants.MeleeRange) meta.Add(Loc.T("spell.range", spell.MaxRange.ToString("0", CultureInfo.InvariantCulture)));
            else if (spell.MaxRange > 0) meta.Add(Loc.T("spell.meleeRange"));
            if (spell.CooldownMs > 0) meta.Add(Loc.T("spell.cooldown", Seconds(spell.CooldownMs)));
            _tooltipMeta.text = string.Join("   ", meta);
            _tooltipBody.text = spell.Description;
            _tooltip.RemoveFromClassList("hidden");

            var bound = anchor.worldBound;
            var root = _hud.layout;
            _tooltip.style.left = Mathf.Clamp(bound.x + bound.width * 0.5f - 160f, 8f, Mathf.Max(8f, root.width - 330f));
            if (placement == 0)
            {
                _tooltip.style.top = StyleKeyword.Auto;
                _tooltip.style.bottom = root.height - bound.y + 8f;
            }
            else
            {
                _tooltip.style.bottom = StyleKeyword.Auto;
                _tooltip.style.top = bound.yMax + 18f;
            }
        }

        /// <summary>A plain tooltip (the pet bar's orders), placed like a spell tooltip under its anchor.</summary>
        private void ShowTextTooltip(string title, string body, VisualElement anchor)
        {
            _tooltipTitle.text = title;
            _tooltipMeta.text = "";
            _tooltipBody.text = body;
            _tooltip.RemoveFromClassList("hidden");
            var bound = anchor.worldBound;
            var root = _hud.layout;
            _tooltip.style.left = Mathf.Clamp(bound.x + bound.width * 0.5f - 160f, 8f, Mathf.Max(8f, root.width - 330f));
            _tooltip.style.bottom = StyleKeyword.Auto;
            _tooltip.style.top = bound.yMax + 18f;
        }

        private void HideTooltip() => _tooltip.AddToClassList("hidden");

        private static string Seconds(double ms)
        {
            double s = ms / 1000.0;
            if (s >= 90) return Mathf.CeilToInt((float)(s / 60)) + "m";
            return s >= 10 ? Mathf.CeilToInt((float)s) + "s" : s.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
