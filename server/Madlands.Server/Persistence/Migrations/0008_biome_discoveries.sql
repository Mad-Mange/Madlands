-- Biomes (docs/Biomes): the regions a character has set foot in, by their stable ids (content/biomes.json).
-- The first visit gives a little experience, so it must never be forgotten.
ALTER TABLE characters
    ADD COLUMN discovered_biomes TEXT[] NOT NULL DEFAULT '{}';
