ALTER TABLE knowledge_chunks ADD COLUMN clinical_category TEXT;
ALTER TABLE knowledge_chunks ADD COLUMN clinical_priority INTEGER NOT NULL DEFAULT 0;
ALTER TABLE knowledge_chunks ADD COLUMN evidence_kind TEXT NOT NULL DEFAULT 'unknown';

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_clinical_category
ON knowledge_chunks(clinical_category);
