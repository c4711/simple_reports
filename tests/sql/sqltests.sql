-- Synthetic schema and data for the SQL integration suite T-SQL-01…08 (test plan §4.5, implementation plan WP5).
-- SimpleReports.Data.SqlServer.Tests creates a database per target framework (collation Latin1_General_CI_AS, as the
-- host database), runs this script and drops the database afterwards. Statements are separated by GO.

-- ---------------------------------------------------------------- T-SQL-03: the K10 table (spikes/K10_pushdown/schema.sql)
CREATE TABLE dbo.T (
  id int NOT NULL PRIMARY KEY,
  s  nvarchar(50) NULL,
  n  float NULL,
  i  int NULL,
  c  decimal(18,4) NULL,
  d  datetime2(3) NULL,
  dt datetime NULL,
  b  bit NULL
);
GO
INSERT dbo.T VALUES
 (1,  N'abc',       1.5,    1,    1.5,    '2026-01-31T00:00:00', '2026-01-31T00:00:00', 1),
 (2,  N'ABC',       2.5,    2,    2.5,    '2026-01-31T13:05:09', '2026-01-31T13:05:09', 0),
 (3,  N'abc ',      -2.5,   3,    -2.5,   '2026-01-30T23:59:59.997', '2026-01-30T23:59:59.997', 1),
 (4,  N'Müller',    1.005,  10,   1.005,  '2026-02-01T00:00:00', '2026-02-01T00:00:00', 0),
 (5,  N'MÜLLER',    2.675,  100,  2.675,  '2026-01-01T00:00:00', '2026-01-01T00:00:00', 1),
 (6,  N'Mueller',   -0.004, -1,   -0.004, '2025-12-31T23:59:59', '2025-12-31T23:59:59', 0),
 (7,  N'Straße',    0,      0,    0,      '1900-01-01T00:00:00', '1900-01-01T00:00:00', 1),
 (8,  N'Strasse',   0.5,    5,    0.5,    '2026-01-31T12:00:00', '2026-01-31T12:00:00', 0),
 (9,  N'',          10,     7,    10,     '2026-01-15T08:00:00', '2026-01-15T08:00:00', 1),
 (10, NULL,         NULL,   NULL, NULL,   NULL,                  NULL,                  NULL),
 (11, N' abc',      100,    2,    100,    '2026-03-01T00:00:00', '2026-03-01T00:00:00', 0),
 (12, N'é',         1.0049999, 3, 1.0049999, '2026-01-31T23:59:59.999', '2026-01-31T23:59:59.997', 1),
 (13, N'e' + NCHAR(0x301), 1.01, 4, 1.01, '2026-01-31T00:00:01', '2026-01-31T00:00:01', 0),
 (14, N'a%b',       NULL,   1,    NULL,   '2026-01-31T00:00:00', NULL,                  NULL),
 (15, N'a_b',       3,      NULL, 3,      NULL,                  '2026-01-31T00:00:00', 1),
 (16, N'a[b',       4,      2,    4,      '2026-01-02T00:00:00', '2026-01-02T00:00:00', NULL),
 (17, N'Zürich',    -1,     3,    -1,     '2026-12-31T00:00:00', '2026-12-31T00:00:00', 1),
 (18, N'zebra',     5.5,    9,    5.5,    '2027-01-01T00:00:00', '2027-01-01T00:00:00', 0),
 (19, N'ß',         6,      1,    6,      '2026-01-31T06:00:00', '2026-01-31T06:00:00', 1),
 (20, N'ss',        7,      NULL, 7,      '2026-01-31T18:00:00', '2026-01-31T18:00:00', 0),
 (21, N'axb',       8,      8,    8,      '2026-02-28T00:00:00', '2026-02-28T00:00:00', 1),
 (22, N'Abc',       NULL,   0,    0,      '2026-01-31T00:00:00', '2026-01-31T00:00:00', NULL),
 (23, N'mike',      1.5,    1,    1.5,    '2026-01-31T00:00:00', '2026-01-31T00:00:00', 1),
 (24, N'M',         -0.5,   -5,   -0.5,   '2026-01-31T00:00:00', '2026-01-31T00:00:00', 0);
GO

-- ---------------------------------------------------------------- T-SQL-01/04/06: invoices, customers, positions
CREATE TABLE dbo.customer (
  CustNo int NOT NULL PRIMARY KEY,
  Name nvarchar(40) NOT NULL,
  Country nchar(2) NULL
);
GO
INSERT dbo.customer VALUES
 (1, N'Alpha', N'DE'), (2, N'Bravo', N'AT'), (3, N'Charlie', N'DE'), (4, N'Delta', NULL), (5, N'Echo', N'CH');
GO
-- 2,600 invoices; customer 6 does not exist (left outer join), every 13th invoice has no customer.
CREATE TABLE dbo.invoice (
  InvNo int NOT NULL PRIMARY KEY,
  CustNo int NULL,
  InvDate datetime NOT NULL,
  Total money NOT NULL,
  Ref nvarchar(20) NULL
);
GO
WITH n AS (SELECT TOP (2600) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects a CROSS JOIN sys.all_objects b)
INSERT dbo.invoice (InvNo, CustNo, InvDate, Total, Ref)
SELECT n,
       CASE WHEN n % 13 = 0 THEN NULL ELSE n % 6 + 1 END,
       DATEADD(minute, n * 97, CAST('2026-01-01' AS datetime)),
       CAST(n % 500 AS money) + CAST(n % 7 AS money) / 4,
       CASE WHEN n % 3 = 0 THEN N'R-' + CAST(n AS nvarchar(10)) + N'   ' END
FROM n;
GO
-- Positions: invoice n has n % 4 positions (none for every 4th invoice); articles A0…A4 with case variants.
CREATE TABLE dbo.position (
  InvNo int NOT NULL,
  PosNo int NOT NULL,
  Article nvarchar(20) NOT NULL,
  Qty int NOT NULL,
  Price decimal(18,2) NOT NULL,
  PRIMARY KEY (InvNo, PosNo)
);
GO
WITH n AS (SELECT TOP (2600) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects a CROSS JOIN sys.all_objects b),
     p AS (SELECT 1 AS p UNION ALL SELECT 2 UNION ALL SELECT 3)
INSERT dbo.position (InvNo, PosNo, Article, Qty, Price)
SELECT n.n, p.p,
       CASE WHEN (n.n + p.p) % 7 = 0 THEN N'a' ELSE N'A' END + CAST((n.n * p.p) % 5 AS nvarchar(2)),
       p.p * 2,
       CAST((n.n * 31 + p.p * 7) % 1000 AS decimal(18,2)) / 10
FROM n JOIN p ON p.p <= n.n % 4;
GO
-- Notes: two for customer 1, one for customer 3, none for the others. An inner join to it filters and repeats rows,
-- so leaving it out (unenforced, no field used) is visible in the row count.
CREATE TABLE dbo.note (
  CustNo int NOT NULL,
  Text nvarchar(40) NOT NULL
);
GO
INSERT dbo.note VALUES (1, N'first'), (1, N'second'), (3, N'third');
GO
-- Discounts per article and country: a join over two field pairs from two tables.
CREATE TABLE dbo.discount (
  Article nvarchar(20) NOT NULL,
  Country nchar(2) NOT NULL,
  Pct decimal(5,2) NOT NULL
);
GO
INSERT dbo.discount VALUES (N'A1', N'DE', 5), (N'A2', N'DE', 7.5), (N'A1', N'AT', 3), (N'A3', N'CH', 10);
GO
-- H6: copies of invoice with the same shape, one in another schema.
CREATE TABLE dbo.invoice_copy (
  InvNo int NOT NULL PRIMARY KEY,
  CustNo int NULL,
  InvDate datetime NOT NULL,
  Total money NOT NULL,
  Ref nvarchar(20) NULL
);
GO
INSERT dbo.invoice_copy SELECT TOP (10) * FROM dbo.invoice ORDER BY InvNo;
GO
CREATE SCHEMA archive;
GO
CREATE TABLE archive.invoice (
  InvNo int NOT NULL PRIMARY KEY,
  CustNo int NULL,
  InvDate datetime NOT NULL,
  Total money NOT NULL,
  Ref nvarchar(20) NULL
);
GO
INSERT archive.invoice VALUES (90001, 1, '2024-05-01T10:00:00', 12.5, NULL), (90002, 2, '2024-06-01T11:00:00', 99, N'old');
GO
CREATE TABLE archive.position (
  InvNo int NOT NULL,
  PosNo int NOT NULL,
  Article nvarchar(20) NOT NULL,
  Qty int NOT NULL,
  Price decimal(18,2) NOT NULL
);
GO
INSERT archive.position VALUES (90001, 1, N'OLD', 1, 12.5), (90002, 1, N'OLD', 3, 33);
GO
-- A table name with a blank and a column name with a bracket (quoting).
CREATE TABLE dbo.[order notes] (
  [Id] int NOT NULL PRIMARY KEY,
  [Note]]x] nvarchar(20) NULL
);
GO
INSERT dbo.[order notes] VALUES (1, N'one'), (2, NULL);
GO

-- ---------------------------------------------------------------- T-SQL-02: every SQL type of the mapping (Q23)
CREATE TABLE dbo.types (
  id int NOT NULL PRIMARY KEY,
  c_char char(6) NULL,
  c_nchar nchar(6) NULL,
  c_varchar varchar(20) NULL,
  c_nvarchar nvarchar(20) NULL,
  c_text text NULL,
  c_ntext ntext NULL,
  c_tinyint tinyint NULL,
  c_smallint smallint NULL,
  c_int int NULL,
  c_bigint bigint NULL,
  c_real real NULL,
  c_float float NULL,
  c_decimal decimal(18,4) NULL,
  c_numeric numeric(10,2) NULL,
  c_money money NULL,
  c_smallmoney smallmoney NULL,
  c_bit bit NULL,
  c_date date NULL,
  c_datetime datetime NULL,
  c_datetime2 datetime2(7) NULL,
  c_smalldatetime smalldatetime NULL,
  c_time time(7) NULL,
  -- not in the mapping
  c_guid uniqueidentifier NULL,
  c_varbinary varbinary(10) NULL,
  c_dto datetimeoffset NULL,
  c_xml xml NULL
);
GO
INSERT dbo.types VALUES
 (1, 'ab', N'äb', 'Müller', N'Straße', 'text', N'ntext ß', 255, -32768, 2147483647, 9007199254740993, 1.5, 1.005, 12345.6789, -0.05,
     922337203685477.5807, -214748.3648, 1, '2026-01-31', '2026-01-31T13:05:09.997', '2026-01-31T23:59:59.9999999', '2026-01-31T13:05:00',
     '23:59:59.9999999', '6F9619FF-8B86-D011-B42D-00C04FC964FF', 0x0102, '2026-01-31T13:05:09+01:00', N'<a/>'),
 (2, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL,
     NULL, NULL, NULL, NULL),
 (3, '  x   ', N'', '', N' lead  ', '', N'', 0, 0, -1, -9007199254740993, -0.1, 2.675, -0.0001, 99999999.99,
     0, 0.0001, 0, '0001-01-01', '1753-01-01T00:00:00', '9999-12-31T23:59:59.5', '2079-06-06T23:59:00',
     '00:00:00.5', NULL, NULL, NULL, NULL);
GO

-- ---------------------------------------------------------------- T-SQL-05: a table hostile SQL would try to change
CREATE TABLE dbo.canary (id int NOT NULL);
GO
INSERT dbo.canary VALUES (1);
GO
