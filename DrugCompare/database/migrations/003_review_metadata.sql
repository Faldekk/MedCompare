ALTER TABLE chpl_documents ADD COLUMN reviewed_at TEXT;
ALTER TABLE chpl_documents ADD COLUMN reviewed_by TEXT;
ALTER TABLE chpl_documents ADD COLUMN review_note TEXT;
ALTER TABLE chpl_sections ADD COLUMN reviewed_at TEXT;
ALTER TABLE chpl_sections ADD COLUMN reviewed_by TEXT;
ALTER TABLE chpl_sections ADD COLUMN review_note TEXT;
ALTER TABLE knowledge_chunks ADD COLUMN reviewed_at TEXT;
ALTER TABLE knowledge_chunks ADD COLUMN reviewed_by TEXT;
ALTER TABLE knowledge_chunks ADD COLUMN review_note TEXT;

CREATE TABLE IF NOT EXISTS audit_logs (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    event_type TEXT NOT NULL,
    details TEXT NULL,
    created_at TEXT NOT NULL
);
