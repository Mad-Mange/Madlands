-- Warlock (docs/Warlock): the companion out when a character logs out comes back with it at login, as it was.
-- No row: no companion (none was out, it died, or it was sent away).

CREATE TABLE character_companions (
    character_id     BIGINT   NOT NULL PRIMARY KEY REFERENCES characters (id) ON DELETE CASCADE,
    creature_id      INTEGER  NOT NULL,   -- content/creatures.json id
    summon_spell_id  BIGINT   NOT NULL,   -- content/spells.json id of the spell that called it
    health           INTEGER  NOT NULL,
    power            INTEGER  NOT NULL,
    reaction         SMALLINT NOT NULL,   -- PetReaction: 0 passive, 1 defensive, 2 aggressive
    autocast         BIGINT[] NOT NULL    -- abilities whose autocast is on
);
