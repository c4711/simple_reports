-- Synthetic schema and data for the phase 0b spike (implementation plan S2, test plan T-HOST-01).
-- Run against a dedicated test database; HostSmoke creates and drops it. Statements are separated by GO.
-- The same rows are generated in memory by tests/Shared/SpikeData.cs (keep in sync).
CREATE TABLE dbo.customers (
  CustomerNo int NOT NULL PRIMARY KEY,
  Name nvarchar(60) NOT NULL,
  Country nchar(2) NULL
);
GO
INSERT dbo.customers (CustomerNo, Name, Country) VALUES
 (1, N'Alpha Trading', N'DE'),
 (2, N'Bravo Supplies', N'AT'),
 (3, N'Charlie & Sons', N'DE'),
 (4, N'Delta Logistics  ', N'CH'),
 (5, N'Echo Market', N'DE'),
 (6, N'Foxtrot Foods', NULL),
 (7, N'Golf Garage', N'DE'),
 (8, N'Hotel Halle', N'AT');
GO
CREATE TABLE dbo.orders (
  OrderNo int NOT NULL PRIMARY KEY,
  CustomerNo int NOT NULL,
  OrderDate datetime NOT NULL,
  Amount decimal(18,2) NOT NULL,
  Status nvarchar(10) NOT NULL
);
GO
CREATE TABLE dbo.orders_archive (
  OrderNo int NOT NULL PRIMARY KEY,
  CustomerNo int NOT NULL,
  OrderDate datetime NOT NULL,
  Amount decimal(18,2) NOT NULL,
  Status nvarchar(10) NOT NULL
);
GO
-- 150 orders: n = 1..150
WITH n AS (SELECT TOP (150) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects)
INSERT dbo.orders (OrderNo, CustomerNo, OrderDate, Amount, Status)
SELECT 1000 + n,
       (n * 7) % 8 + 1,
       DATEADD(hour, (n * 5) % 24, DATEADD(day, (n * 37) % 365, CAST('2026-01-01' AS datetime))),
       CAST((n * 137) % 2000 AS decimal(18,2)) + CAST(n % 4 AS decimal(18,2)) * 0.25,
       CASE WHEN n % 5 = 0 THEN N'open' ELSE N'paid' END
FROM n;
GO
-- 40 archived orders: n = 1..40
WITH n AS (SELECT TOP (40) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects)
INSERT dbo.orders_archive (OrderNo, CustomerNo, OrderDate, Amount, Status)
SELECT 500 + n,
       (n * 3) % 8 + 1,
       DATEADD(day, (n * 11) % 365, CAST('2025-01-01' AS datetime)),
       CAST((n * 71) % 900 AS decimal(18,2)),
       CASE WHEN n % 4 = 0 THEN N'open' ELSE N'paid' END
FROM n;
GO
