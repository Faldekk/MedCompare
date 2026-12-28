ALTER TABLE knowledge_chunks ADD COLUMN parent_section_id INTEGER;
ALTER TABLE knowledge_chunks ADD COLUMN chunk_index INTEGER NOT NULL DEFAULT 0;

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_parent_section
ON knowledge_chunks(parent_section_id, chunk_index);
