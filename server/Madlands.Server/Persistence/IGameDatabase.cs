using Madlands.Shared.Game;

namespace Madlands.Server.Persistence;

public sealed record AccountRecord(long Id, string Username, string PasswordHash);

/// <param name="Health">Current health; null = full (a new character).</param>
/// <param name="Power">Current mana/rage; null = the class default.</param>
/// <param name="Money">Copper.</param>
/// <param name="StarterKit">The class's starting items were handed out.</param>
/// <param name="RestedXp">Rested experience left.</param>
/// <param name="LastSavedUtc">The last save (at logout, for an offline character); null if never saved.</param>
public sealed record CharacterRecord(
    long Id, long AccountId, string Name, byte Race, byte Class, byte Level,
    ushort MapId, float X, float Y, float Z, float Yaw, int Xp = 0, int? Health = null, int? Power = null,
    long Money = 0, bool StarterKit = false, int RestedXp = 0, DateTime? LastSavedUtc = null,
    ushort HomeMapId = 0, float HomeX = 0, float HomeY = 0, float HomeZ = 0, float HomeYaw = 0, long HomeReadyAtMs = 0,
    string[]? DiscoveredBiomes = null)
{
    /// <summary>The biomes the character has set foot in (docs/Biomes); empty for one that never left before biomes existed.</summary>
    public IReadOnlyList<string> Discovered => DiscoveredBiomes ?? Array.Empty<string>();
}

/// <summary>A stack in a slot (see ItemPos).</summary>
public readonly record struct ItemRecord(byte Container, byte Slot, uint ItemId, int Count);

/// <summary>A quest in the log (<paramref name="Rewarded"/> false, with objective counts) or one turned in.</summary>
public readonly record struct QuestRecord(uint QuestId, bool Rewarded, int[] Progress);

/// <summary>A long buff kept over logging out (<see cref="Combat.AuraSystem.Persists"/>); its time stands still while offline.</summary>
public readonly record struct AuraRecord(uint SpellId, int CasterLevel, int Stacks, int RemainingMs);

/// <summary>
/// The companion a character had out when it was saved (docs/Warlock): it comes back next to it at login, as it was.
/// <paramref name="Autocast"/> lists the abilities whose autocast is on.
/// </summary>
public sealed record CompanionRecord(int CreatureId, uint SummonSpellId, int Health, int Power, PetReaction Reaction, uint[] Autocast);

/// <summary>A character's items, quests, long buffs and companion, loaded when it enters the world.</summary>
public sealed record CharacterData(
    IReadOnlyList<ItemRecord> Items, IReadOnlyList<QuestRecord> Quests, IReadOnlyList<AuraRecord>? Auras = null, CompanionRecord? Companion = null)
{
    public static readonly CharacterData Empty = new(Array.Empty<ItemRecord>(), Array.Empty<QuestRecord>());

    public IReadOnlyList<AuraRecord> SavedAuras => Auras ?? Array.Empty<AuraRecord>();
}

/// <summary>What the write-behind saver persists for an online character. The arrays are copies owned by the snapshot.</summary>
public readonly record struct CharacterSnapshot(
    long CharacterId, ushort MapId, float X, float Y, float Z, float Yaw, byte Level, int Xp, int Health, int Power,
    long Money, bool StarterKit, ItemRecord[] Items, QuestRecord[] Quests, int RestedXp = 0, AuraRecord[]? Auras = null,
    ushort HomeMapId = 0, float HomeX = 0, float HomeY = 0, float HomeZ = 0, float HomeYaw = 0, long HomeReadyAtMs = 0,
    CompanionRecord? Companion = null, string[]? DiscoveredBiomes = null);

public enum CreateCharacterOutcome
{
    Created,
    NameTaken,
    TooManyCharacters,
}

/// <summary>
/// All persistence the game needs. Implementations: <see cref="PostgresGameDatabase"/> (production)
/// and <see cref="InMemoryGameDatabase"/> (tests, quick local runs). Every method is safe to call
/// concurrently and must never be awaited on the game loop thread.
/// </summary>
public interface IGameDatabase
{
    /// <summary>Returns the new account id, or null if the (normalized) username is taken.</summary>
    Task<long?> CreateAccountAsync(string username, string passwordHash, CancellationToken ct = default);
    Task<AccountRecord?> FindAccountAsync(string username, CancellationToken ct = default);
    Task TouchLoginAsync(long accountId, CancellationToken ct = default);
    /// <summary>0 for players; higher levels may use GM commands.</summary>
    Task<int> GetGmLevelAsync(long accountId, CancellationToken ct = default);
    /// <summary>Admin: grants or revokes GM commands. False if the (normalized) account does not exist.</summary>
    Task<bool> SetGmLevelAsync(string username, int level, CancellationToken ct = default);
    /// <summary>Admin: replaces the password hash and ends the account's sessions. False if the account does not exist.</summary>
    Task<bool> SetPasswordAsync(string username, string passwordHash, CancellationToken ct = default);

    Task CreateSessionAsync(byte[] tokenHash, long accountId, DateTime expiresUtc, CancellationToken ct = default);
    /// <summary>Account id for a valid, unexpired session; null otherwise.</summary>
    Task<long?> FindSessionAccountAsync(byte[] tokenHash, DateTime nowUtc, CancellationToken ct = default);
    Task DeleteSessionAsync(byte[] tokenHash, CancellationToken ct = default);
    /// <summary>Deletes sessions that expired before <paramref name="nowUtc"/>; returns how many.</summary>
    Task<int> DeleteExpiredSessionsAsync(DateTime nowUtc, CancellationToken ct = default);

    Task<IReadOnlyList<CharacterRecord>> ListCharactersAsync(long accountId, CancellationToken ct = default);
    /// <summary>Atomically enforces the per-account limit and realm-wide unique names. Id of <paramref name="template"/> is ignored.</summary>
    Task<(CreateCharacterOutcome Outcome, CharacterRecord? Character)> CreateCharacterAsync(CharacterRecord template, int maxPerAccount, CancellationToken ct = default);
    /// <summary>Soft-deletes (frees the name, keeps the row). False if not found or not owned by the account.</summary>
    Task<bool> DeleteCharacterAsync(long accountId, long characterId, CancellationToken ct = default);
    /// <summary>Null if the character does not exist, is deleted, or belongs to another account.</summary>
    Task<CharacterRecord?> LoadCharacterAsync(long accountId, long characterId, CancellationToken ct = default);
    /// <summary>Items, quests, long buffs and the companion of a character (call after <see cref="LoadCharacterAsync"/> checked ownership).</summary>
    Task<CharacterData> LoadCharacterDataAsync(long characterId, CancellationToken ct = default);
    /// <summary>Writes the character row, its items, quests, long buffs and companion in one transaction.</summary>
    Task SaveCharacterAsync(CharacterSnapshot snapshot, CancellationToken ct = default);
}
