-- コード生成ラボの DB（LangGenLabDb）。何度流しても同じ結果になるように、無いものだけ作る。
-- m_ はマスター（定義）、t_ は記録（取得・差分・履歴・生成のキャッシュ）。

IF OBJECT_ID(N'dbo.m_meta', N'U') IS NULL
CREATE TABLE dbo.m_meta (
    meta_key   NVARCHAR(100) NOT NULL PRIMARY KEY,
    meta_value NVARCHAR(MAX) NOT NULL
);

IF OBJECT_ID(N'dbo.m_language', N'U') IS NULL
CREATE TABLE dbo.m_language (
    lang_code      VARCHAR(20)    NOT NULL PRIMARY KEY,
    lang_name      NVARCHAR(50)   NOT NULL,
    vendor         VARCHAR(20)    NOT NULL,
    provider       NVARCHAR(200)  NOT NULL,
    summary        NVARCHAR(1000) NOT NULL,
    paradigm       NVARCHAR(200)  NOT NULL,
    typing         NVARCHAR(200)  NOT NULL,
    generated_form NVARCHAR(300)  NOT NULL,
    runtime_text   NVARCHAR(300)  NOT NULL,
    runtime_group  NVARCHAR(50)   NOT NULL,
    official_home  NVARCHAR(400)  NOT NULL,
    sort_order     INT            NOT NULL
);

IF OBJECT_ID(N'dbo.m_pipeline_stage', N'U') IS NULL
CREATE TABLE dbo.m_pipeline_stage (
    lang_code   VARCHAR(20)    NOT NULL,
    seq         INT            NOT NULL,
    stage_key   VARCHAR(30)    NOT NULL,
    stage_name  NVARCHAR(50)   NOT NULL,
    input_text  NVARCHAR(100)  NOT NULL,
    output_text NVARCHAR(100)  NOT NULL,
    detail      NVARCHAR(1000) NOT NULL,
    view_kind   VARCHAR(20)    NOT NULL,
    CONSTRAINT PK_m_pipeline_stage PRIMARY KEY (lang_code, seq)
);

IF OBJECT_ID(N'dbo.m_lesson', N'U') IS NULL
CREATE TABLE dbo.m_lesson (
    lesson_id     VARCHAR(40)    NOT NULL PRIMARY KEY,
    lang_code     VARCHAR(20)    NOT NULL,
    topic         VARCHAR(20)    NOT NULL,
    seq           INT            NOT NULL,
    title         NVARCHAR(200)  NOT NULL,
    code_text     NVARCHAR(MAX)  NOT NULL,
    points_json   NVARCHAR(MAX)  NOT NULL,
    notes_json    NVARCHAR(MAX)  NOT NULL,
    watch_point   NVARCHAR(2000) NOT NULL,
    conceptual    NVARCHAR(MAX)  NOT NULL,
    spec_url      NVARCHAR(400)  NOT NULL
);

IF OBJECT_ID(N'dbo.m_source', N'U') IS NULL
CREATE TABLE dbo.m_source (
    source_code VARCHAR(40)    NOT NULL PRIMARY KEY,
    lang_code   VARCHAR(20)    NOT NULL,
    kind_label  NVARCHAR(30)   NOT NULL,
    title       NVARCHAR(300)  NOT NULL,
    home_url    NVARCHAR(400)  NOT NULL,
    enabled     BIT            NOT NULL CONSTRAINT DF_m_source_enabled DEFAULT (1)
);

-- 字句の定義（キーワード・演算子）。同じ語でも区分が違えば別の行（例: F# の const は予約語と将来の予約の両方）
-- 語・版・機能名は大文字小文字を区別する照合順序にする（Rust の self と Self は別のキーワード）
IF OBJECT_ID(N'dbo.m_spec_item', N'U') IS NULL
CREATE TABLE dbo.m_spec_item (
    item_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lang_code     VARCHAR(20)    NOT NULL,
    category      NVARCHAR(20)   NOT NULL,
    term          NVARCHAR(100)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    summary       NVARCHAR(1000) NOT NULL,
    doc_url       NVARCHAR(500)  NOT NULL,
    source_code   VARCHAR(40)    NOT NULL,
    first_seen_at DATETIME2(0)   NOT NULL,
    updated_at    DATETIME2(0)   NOT NULL,
    CONSTRAINT UQ_m_spec_item UNIQUE (lang_code, category, term)
);

IF OBJECT_ID(N'dbo.m_version', N'U') IS NULL
CREATE TABLE dbo.m_version (
    version_id    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lang_code     VARCHAR(20)    NOT NULL,
    version_name  NVARCHAR(50)   COLLATE Latin1_General_100_BIN2 NOT NULL,
    released_on   DATE           NULL,
    channel       NVARCHAR(30)   NOT NULL,
    detail        NVARCHAR(300)  NOT NULL,
    doc_url       NVARCHAR(500)  NOT NULL,
    source_code   VARCHAR(40)    NOT NULL,
    first_seen_at DATETIME2(0)   NOT NULL,
    updated_at    DATETIME2(0)   NOT NULL,
    CONSTRAINT UQ_m_version UNIQUE (lang_code, version_name)
);

IF OBJECT_ID(N'dbo.m_feature', N'U') IS NULL
CREATE TABLE dbo.m_feature (
    feature_id    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lang_code     VARCHAR(20)    NOT NULL,
    version_name  NVARCHAR(50)   COLLATE Latin1_General_100_BIN2 NOT NULL,
    title         NVARCHAR(300)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    summary       NVARCHAR(300)  NOT NULL,
    doc_url       NVARCHAR(500)  NOT NULL,
    source_code   VARCHAR(40)    NOT NULL,
    first_seen_at DATETIME2(0)   NOT NULL,
    CONSTRAINT UQ_m_feature UNIQUE (lang_code, version_name, title)
);

IF OBJECT_ID(N'dbo.t_fetch_run', N'U') IS NULL
CREATE TABLE dbo.t_fetch_run (
    run_id        BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    started_at    DATETIME2(0)   NOT NULL,
    finished_at   DATETIME2(0)   NULL,
    triggered_by  NVARCHAR(100)  NOT NULL,
    source_count  INT            NOT NULL CONSTRAINT DF_t_fetch_run_sc DEFAULT (0),
    ok_count      INT            NOT NULL CONSTRAINT DF_t_fetch_run_ok DEFAULT (0),
    fail_count    INT            NOT NULL CONSTRAINT DF_t_fetch_run_ng DEFAULT (0),
    diff_count    INT            NOT NULL CONSTRAINT DF_t_fetch_run_df DEFAULT (0),
    applied_count INT            NOT NULL CONSTRAINT DF_t_fetch_run_ap DEFAULT (0),
    note          NVARCHAR(500)  NOT NULL CONSTRAINT DF_t_fetch_run_nt DEFAULT (N'')
);

IF OBJECT_ID(N'dbo.t_fetch_result', N'U') IS NULL
CREATE TABLE dbo.t_fetch_result (
    run_id          BIGINT         NOT NULL,
    source_code     VARCHAR(40)    NOT NULL,
    success         BIT            NOT NULL,
    http_status     INT            NOT NULL,
    bytes           BIGINT         NOT NULL,
    sha256          CHAR(64)       NOT NULL,
    item_count      INT            NOT NULL,
    elapsed_ms      BIGINT         NOT NULL,
    message         NVARCHAR(1000) NOT NULL,
    content_changed BIT            NOT NULL,
    fetched_at      DATETIME2(0)   NOT NULL,
    CONSTRAINT PK_t_fetch_result PRIMARY KEY (run_id, source_code)
);

IF OBJECT_ID(N'dbo.t_diff', N'U') IS NULL
CREATE TABLE dbo.t_diff (
    diff_id        BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    run_id         BIGINT         NOT NULL,
    source_code    VARCHAR(40)    NOT NULL,
    lang_code      VARCHAR(20)    NOT NULL,
    record_kind    VARCHAR(10)    NOT NULL,
    change_type    NVARCHAR(10)   NOT NULL,
    category       NVARCHAR(50)   NOT NULL,
    item_key       NVARCHAR(300)  NOT NULL,
    old_category   NVARCHAR(50)   NOT NULL,
    old_value      NVARCHAR(1000) NOT NULL,
    new_value      NVARCHAR(1000) NOT NULL,
    payload_json   NVARCHAR(MAX)  NOT NULL,
    blocked_reason NVARCHAR(500)  NOT NULL,
    applied        BIT            NOT NULL CONSTRAINT DF_t_diff_applied DEFAULT (0),
    applied_at     DATETIME2(0)   NULL
);

IF OBJECT_ID(N'dbo.t_change_history', N'U') IS NULL
CREATE TABLE dbo.t_change_history (
    history_id   BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    changed_at   DATETIME2(0)   NOT NULL,
    run_id       BIGINT         NULL,
    lang_code    VARCHAR(20)    NOT NULL,
    record_kind  VARCHAR(10)    NOT NULL,
    change_type  NVARCHAR(10)   NOT NULL,
    category     NVARCHAR(50)   NOT NULL,
    item_key     NVARCHAR(300)  NOT NULL,
    old_value    NVARCHAR(1000) NOT NULL,
    new_value    NVARCHAR(1000) NOT NULL,
    source_code  VARCHAR(40)    NOT NULL,
    changed_by   NVARCHAR(100)  NOT NULL
);

-- 生成の結果のキャッシュ。低スペックの PC でも、一度生成したレッスンは待たずに見られるようにする
IF OBJECT_ID(N'dbo.t_generation_cache', N'U') IS NULL
CREATE TABLE dbo.t_generation_cache (
    cache_key    CHAR(64)       NOT NULL PRIMARY KEY,
    lang_code    VARCHAR(20)    NOT NULL,
    tool_name    NVARCHAR(100)  NOT NULL,
    tool_version NVARCHAR(100)  NOT NULL,
    created_at   DATETIME2(0)   NOT NULL,
    elapsed_ms   BIGINT         NOT NULL,
    result_json  NVARCHAR(MAX)  NOT NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_t_change_history_changed')
CREATE INDEX IX_t_change_history_changed ON dbo.t_change_history (changed_at DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_t_diff_run')
CREATE INDEX IX_t_diff_run ON dbo.t_diff (run_id);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_m_spec_item_source')
CREATE INDEX IX_m_spec_item_source ON dbo.m_spec_item (source_code);

-- 実行環境（.NET SDK・JDK・Python など）の作成・最新化の記録
IF OBJECT_ID(N'dbo.t_environment_history', N'U') IS NULL
CREATE TABLE dbo.t_environment_history (
    history_id    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    started_at    DATETIME2(0)   NOT NULL,
    finished_at   DATETIME2(0)   NULL,
    runtime_key   VARCHAR(20)    NOT NULL,
    runtime_title NVARCHAR(100)  NOT NULL,
    action        NVARCHAR(10)   NOT NULL,   -- 作成・最新化・確認
    old_version   NVARCHAR(100)  NOT NULL,
    new_version   NVARCHAR(100)  NOT NULL,
    is_preview    BIT            NOT NULL,
    result        NVARCHAR(10)   NOT NULL,   -- 成功・失敗・中止
    download_url  NVARCHAR(500)  NOT NULL,
    hash_text     NVARCHAR(200)  NOT NULL,
    install_dir   NVARCHAR(400)  NOT NULL,
    message       NVARCHAR(MAX)  NOT NULL,
    run_by        NVARCHAR(100)  NOT NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_t_environment_history_started')
CREATE INDEX IX_t_environment_history_started ON dbo.t_environment_history (started_at DESC);
