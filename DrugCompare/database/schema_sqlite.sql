-- ============================================================
-- Knowledge Base / ChPL / RAG
-- ============================================================

CREATE TABLE IF NOT EXISTS chpl_documents (
    id INTEGER PRIMARY KEY AUTOINCREMENT,

    rpl_product_id INTEGER,
    product_name TEXT,
    chpl_url TEXT,

    source_file TEXT,
    local_file_path TEXT,
    file_hash TEXT,

    document_type TEXT NOT NULL DEFAULT 'ChPL',
    language TEXT NOT NULL DEFAULT 'pl',

    parser_version TEXT,
    review_status TEXT NOT NULL DEFAULT 'needs_review',

    imported_at TEXT NOT NULL,
    parsed_at TEXT,

    FOREIGN KEY (rpl_product_id)
        REFERENCES polish_drug_registry_items(id)
);

CREATE TABLE IF NOT EXISTS chpl_sections (
    id INTEGER PRIMARY KEY AUTOINCREMENT,

    chpl_document_id INTEGER NOT NULL,

    section_number TEXT NOT NULL,
    section_title TEXT,
    section_type TEXT,

    text TEXT NOT NULL,
    text_hash TEXT,

    review_status TEXT NOT NULL DEFAULT 'needs_review',
    created_at TEXT NOT NULL,

    FOREIGN KEY (chpl_document_id)
        REFERENCES chpl_documents(id)
        ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS knowledge_chunks (
    id INTEGER PRIMARY KEY AUTOINCREMENT,

    source_type TEXT NOT NULL,
    source_id INTEGER,

    source_title TEXT NOT NULL,
    product_name TEXT,
    active_substance TEXT,

    section_number TEXT,
    section_title TEXT,

    chunk_text TEXT NOT NULL,
    chunk_hash TEXT NOT NULL,

    review_status TEXT NOT NULL DEFAULT 'needs_review',
    source_url TEXT,

    created_at TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_chpl_documents_product
ON chpl_documents(product_name);

CREATE INDEX IF NOT EXISTS idx_chpl_documents_review_status
ON chpl_documents(review_status);

CREATE INDEX IF NOT EXISTS idx_chpl_documents_rpl_product
ON chpl_documents(rpl_product_id);

CREATE INDEX IF NOT EXISTS idx_chpl_sections_document
ON chpl_sections(chpl_document_id);

CREATE INDEX IF NOT EXISTS idx_chpl_sections_number
ON chpl_sections(section_number);

CREATE INDEX IF NOT EXISTS idx_chpl_sections_review_status
ON chpl_sections(review_status);

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_source_type
ON knowledge_chunks(source_type);

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_source_id
ON knowledge_chunks(source_id);

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_product_name
ON knowledge_chunks(product_name);

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_section_number
ON knowledge_chunks(section_number);

CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_review_status
ON knowledge_chunks(review_status);

CREATE UNIQUE INDEX IF NOT EXISTS idx_knowledge_chunks_hash
ON knowledge_chunks(chunk_hash);

CREATE VIRTUAL TABLE IF NOT EXISTS knowledge_chunks_fts
USING fts5(
    source_title,
    product_name,
    active_substance,
    section_number,
    section_title,
    chunk_text,
    content='knowledge_chunks',
    content_rowid='id'
);

CREATE TRIGGER IF NOT EXISTS knowledge_chunks_ai
AFTER INSERT ON knowledge_chunks
BEGIN
    INSERT INTO knowledge_chunks_fts (
        rowid,
        source_title,
        product_name,
        active_substance,
        section_number,
        section_title,
        chunk_text
    )
    VALUES (
        new.id,
        new.source_title,
        new.product_name,
        new.active_substance,
        new.section_number,
        new.section_title,
        new.chunk_text
    );
END;

CREATE TRIGGER IF NOT EXISTS knowledge_chunks_ad
AFTER DELETE ON knowledge_chunks
BEGIN
    INSERT INTO knowledge_chunks_fts (
        knowledge_chunks_fts,
        rowid,
        source_title,
        product_name,
        active_substance,
        section_number,
        section_title,
        chunk_text
    )
    VALUES (
        'delete',
        old.id,
        old.source_title,
        old.product_name,
        old.active_substance,
        old.section_number,
        old.section_title,
        old.chunk_text
    );
END;

CREATE TRIGGER IF NOT EXISTS knowledge_chunks_au
AFTER UPDATE ON knowledge_chunks
BEGIN
    INSERT INTO knowledge_chunks_fts (
        knowledge_chunks_fts,
        rowid,
        source_title,
        product_name,
        active_substance,
        section_number,
        section_title,
        chunk_text
    )
    VALUES (
        'delete',
        old.id,
        old.source_title,
        old.product_name,
        old.active_substance,
        old.section_number,
        old.section_title,
        old.chunk_text
    );

    INSERT INTO knowledge_chunks_fts (
        rowid,
        source_title,
        product_name,
        active_substance,
        section_number,
        section_title,
        chunk_text
    )
    VALUES (
        new.id,
        new.source_title,
        new.product_name,
        new.active_substance,
        new.section_number,
        new.section_title,
        new.chunk_text
    );
END;