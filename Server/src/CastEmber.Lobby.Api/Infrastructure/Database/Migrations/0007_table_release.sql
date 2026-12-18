-- 기획 수치표 배포 버전. 기획자가 /tables 페이지에서 올린 엑셀 묶음 하나가 한 행이다. (12/16 결정)
-- 지금 쓰는 버전 = published_at이 있고 withdrawn_at이 없는 것 중 번호가 가장 큰 것.
-- 예전 버전으로 되돌리면 그보다 새 버전들에 withdrawn_at이 적힌다.
CREATE TABLE table_release (
  release_id        BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
  -- 계정을 지워도 기록은 남아야 해서 외래 키 대신 그때의 번호와 이름을 적어 둔다.
  uploaded_by_id    BIGINT UNSIGNED NOT NULL,
  uploaded_by_name  VARCHAR(64)  NOT NULL,
  note              VARCHAR(200) NOT NULL,
  -- 게임이 받는 표 묶음(JSON 배열)
  tables_json       MEDIUMTEXT   NOT NULL,
  -- 표·열 목록(한 줄에 하나). 예전 빌드가 읽을 수 있는 표인지 확인한다.
  structure         MEDIUMTEXT   NOT NULL,
  -- 올린 엑셀 원본 묶음. 바꾼 파일만 올려도 나머지를 여기서 채우고, 개발자가 받아 코드를 만든다.
  source_zip        MEDIUMBLOB   NOT NULL,
  created_at        DATETIME(6)  NOT NULL,
  published_at      DATETIME(6)  NULL,
  published_by_name VARCHAR(64)  NULL,
  withdrawn_at      DATETIME(6)  NULL,
  PRIMARY KEY (release_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
