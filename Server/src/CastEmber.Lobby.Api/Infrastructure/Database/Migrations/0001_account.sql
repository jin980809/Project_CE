-- 계정과 로그인 세션
-- 진행 데이터(가방·장비·레벨)는 섬 저장에 있고, 계정에는 로그인 정보와 닉네임·외형만 둔다.

CREATE TABLE account (
  account_id          BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  -- 삭제된 계정은 NULL로 비워서 같은 아이디로 다시 가입할 수 있게 한다.
  login_id            VARCHAR(32)  NULL,
  password_hash       VARCHAR(255) NOT NULL,
  recovery_code_hash  VARCHAR(255) NOT NULL,
  -- 첫 로그인 뒤에 정하므로 처음에는 NULL. 삭제하면 바로 다른 사람이 쓸 수 있게 NULL로 비운다.
  nickname            VARCHAR(32)  NULL,
  appearance          LONGTEXT     NULL,
  status              TINYINT      NOT NULL DEFAULT 0 COMMENT '0 = 정상, 1 = 삭제',
  created_at          DATETIME(6)  NOT NULL,
  last_login_at       DATETIME(6)  NULL,
  nickname_changed_at DATETIME(6)  NULL,
  deleted_at          DATETIME(6)  NULL,
  PRIMARY KEY (account_id),
  -- utf8mb4_unicode_ci라서 대소문자가 달라도 같은 값으로 보고 중복을 막는다.
  UNIQUE KEY ux_account_login_id (login_id),
  UNIQUE KEY ux_account_nickname (nickname)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE auth_session (
  session_id    BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  account_id    BIGINT UNSIGNED NOT NULL,
  -- 토큰 원문은 저장하지 않고 SHA-256 값만 저장한다. DB가 유출돼도 토큰을 쓸 수 없다.
  token_hash    BINARY(32)  NOT NULL,
  created_at    DATETIME(6) NOT NULL,
  expires_at    DATETIME(6) NOT NULL,
  revoked_at    DATETIME(6) NULL,
  revoke_reason VARCHAR(32) NULL,
  PRIMARY KEY (session_id),
  UNIQUE KEY ux_auth_session_token (token_hash),
  KEY ix_auth_session_account (account_id),
  CONSTRAINT fk_auth_session_account FOREIGN KEY (account_id) REFERENCES account (account_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
