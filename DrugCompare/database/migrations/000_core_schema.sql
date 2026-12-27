-- Schema only. No clinical datasets, credentials or seed records.
-- Keep interaction direction/severity as imported; do not silently deduplicate.
CREATE TABLE IF NOT EXISTS active_substances (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL,
    normalized_name TEXT NOT NULL DEFAULT '',
    ddinter_id TEXT,
    source TEXT,
    source_version TEXT,
    imported_at TEXT
);

CREATE TABLE IF NOT EXISTS drugs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL,
    normalized_name TEXT NOT NULL DEFAULT '',
    source TEXT,
    source_version TEXT,
    imported_at TEXT
);

CREATE TABLE IF NOT EXISTS drug_active_substances (
    drug_id INTEGER NOT NULL REFERENCES drugs(id),
    active_substance_id INTEGER NOT NULL REFERENCES active_substances(id),
    PRIMARY KEY (drug_id, active_substance_id)
);

CREATE TABLE IF NOT EXISTS active_substance_synonyms (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    active_substance_id INTEGER NOT NULL REFERENCES active_substances(id),
    synonym TEXT NOT NULL,
    normalized_synonym TEXT NOT NULL,
    source TEXT,
    created_at TEXT NOT NULL,
    UNIQUE (active_substance_id, normalized_synonym)
);

CREATE TABLE IF NOT EXISTS substance_interactions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    substance_a_id INTEGER NOT NULL REFERENCES active_substances(id),
    substance_b_id INTEGER NOT NULL REFERENCES active_substances(id),
    severity TEXT,
    source TEXT
);

CREATE TABLE IF NOT EXISTS icd_codes (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    code TEXT NOT NULL,
    title TEXT NOT NULL,
    description TEXT,
    chapter TEXT,
    parent_code TEXT,
    source TEXT,
    source_version TEXT,
    imported_at TEXT
);

CREATE TABLE IF NOT EXISTS polish_drug_registry_items (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    rpl_id TEXT,
    product_name TEXT NOT NULL,
    normalized_product_name TEXT NOT NULL DEFAULT '',
    active_substance_text TEXT,
    strength TEXT,
    pharmaceutical_form TEXT,
    marketing_authorization_holder TEXT,
    authorization_number TEXT,
    authorization_validity TEXT,
    product_type TEXT,
    procedure_type TEXT,
    chpl_url TEXT,
    leaflet_url TEXT,
    source TEXT,
    source_version TEXT,
    imported_at TEXT
);

CREATE TABLE IF NOT EXISTS interaction_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    accepted_substances_text TEXT NOT NULL,
    results_text TEXT NOT NULL,
    highest_severity TEXT,
    created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS audit_logs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    event_type TEXT NOT NULL,
    details TEXT,
    created_at TEXT NOT NULL
);

-- Normalized names are deliberately not unique: collisions need explicit review.
CREATE INDEX IF NOT EXISTS idx_active_substances_normalized_name ON active_substances(normalized_name);
CREATE INDEX IF NOT EXISTS idx_active_substances_ddinter_id ON active_substances(ddinter_id);
CREATE INDEX IF NOT EXISTS idx_drugs_normalized_name ON drugs(normalized_name);
CREATE INDEX IF NOT EXISTS idx_drug_substances_substance ON drug_active_substances(active_substance_id);
CREATE INDEX IF NOT EXISTS idx_substance_synonyms_normalized ON active_substance_synonyms(normalized_synonym);
CREATE INDEX IF NOT EXISTS idx_substance_interactions_pair ON substance_interactions(substance_a_id, substance_b_id);
CREATE INDEX IF NOT EXISTS idx_substance_interactions_reverse ON substance_interactions(substance_b_id, substance_a_id);
CREATE INDEX IF NOT EXISTS idx_icd_codes_code ON icd_codes(code);
CREATE INDEX IF NOT EXISTS idx_icd_codes_chapter ON icd_codes(chapter);
CREATE INDEX IF NOT EXISTS idx_registry_product_name ON polish_drug_registry_items(product_name);
CREATE INDEX IF NOT EXISTS idx_registry_normalized_name ON polish_drug_registry_items(normalized_product_name);
