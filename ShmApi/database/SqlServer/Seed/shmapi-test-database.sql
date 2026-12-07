/*
    ShmApi SQL Server test database

    Run this script against the database configured by ConnectionStrings:DefaultConnection.
    It creates the SQL tables used by the active ShmApiDbContext and SqlApiAuditService,
    seeds Shiprocket order status reference data, and inserts repeatable sample
    products and API audit records.

    Other business endpoints use the JSON store (data.json), not SQL. The separate,
    older ShmSqlServerDbContext is not registered by the active Program.cs and has a
    different Products schema, so its legacy tables are intentionally not mixed here.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Products
    (
        Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Products PRIMARY KEY,
        Name NVARCHAR(200) NOT NULL,
        Price DECIMAL(18, 2) NOT NULL,
        Description NVARCHAR(2000) NULL,
        ImageUrl NVARCHAR(2048) NULL,
        CreatedAt DATETIMEOFFSET(7) NOT NULL
    );
END;

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.Products')
      AND name = N'IX_Products_Name'
)
BEGIN
    CREATE INDEX IX_Products_Name ON dbo.Products (Name);
END;

IF OBJECT_ID(N'dbo.IntegrationApiCalls', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.IntegrationApiCalls
    (
        ApiCallId BIGINT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_IntegrationApiCalls PRIMARY KEY,
        ProviderKey VARCHAR(32) NOT NULL,
        HttpMethod VARCHAR(10) NOT NULL,
        UpstreamRoute NVARCHAR(512) NOT NULL,
        StartedAt DATETIMEOFFSET(7) NOT NULL,
        CompletedAt DATETIMEOFFSET(7) NULL,
        StatusCode SMALLINT NULL,
        DurationMilliseconds BIGINT NULL,
        ErrorCode NVARCHAR(64) NULL
    );
END;

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.IntegrationApiCalls')
      AND name = N'IX_IntegrationApiCalls_Provider_StartedAt'
)
BEGIN
    CREATE INDEX IX_IntegrationApiCalls_Provider_StartedAt
        ON dbo.IntegrationApiCalls (ProviderKey, StartedAt DESC);
END;

IF OBJECT_ID(N'dbo.IntegrationApiPayloads', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.IntegrationApiPayloads
    (
        ApiCallId BIGINT NOT NULL
            CONSTRAINT PK_IntegrationApiPayloads PRIMARY KEY,
        RequestContentType NVARCHAR(256) NULL,
        RequestBody NVARCHAR(MAX) NULL,
        RequestBodyOmitted BIT NOT NULL
            CONSTRAINT DF_IntegrationApiPayloads_RequestBodyOmitted DEFAULT (0),
        ResponseContentType NVARCHAR(256) NULL,
        ResponseBody NVARCHAR(MAX) NULL,
        ResponseBodyOmitted BIT NOT NULL
            CONSTRAINT DF_IntegrationApiPayloads_ResponseBodyOmitted DEFAULT (0),
        CONSTRAINT FK_IntegrationApiPayloads_IntegrationApiCalls
            FOREIGN KEY (ApiCallId)
            REFERENCES dbo.IntegrationApiCalls (ApiCallId)
            ON DELETE CASCADE
    );
END;

/* Products table: include every mapped column for straightforward API smoke tests. */
IF OBJECT_ID(N'dbo.ShiprocketOrderStatuses', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ShiprocketOrderStatuses
    (
        StatusCode SMALLINT NOT NULL
            CONSTRAINT PK_ShiprocketOrderStatuses PRIMARY KEY,
        StatusLabel NVARCHAR(100) NOT NULL
    );
END;

INSERT INTO dbo.Products (Id, Name, Price, Description, ImageUrl, CreatedAt)
SELECT sample.Id, sample.Name, sample.Price, sample.Description, sample.ImageUrl, sample.CreatedAt
FROM
(
    VALUES
    (
        CONVERT(uniqueidentifier, 'a3cfc02b-5fd3-47ef-83f1-512ab1fb8101'),
        N'Test Mango Pickle', CONVERT(decimal(18,2), 249.00),
        N'Sample product for GET and product lookup endpoint testing.',
        N'https://example.com/test-mango-pickle.jpg',
        CONVERT(datetimeoffset(7), '2026-01-15T10:00:00+00:00')
    ),
    (
        CONVERT(uniqueidentifier, 'a3cfc02b-5fd3-47ef-83f1-512ab1fb8102'),
        N'Test Ragi Laddu', CONVERT(decimal(18,2), 199.00),
        N'Second sample product for list ordering and lookup testing.',
        N'https://example.com/test-ragi-laddu.jpg',
        CONVERT(datetimeoffset(7), '2026-01-15T10:05:00+00:00')
    )
) AS sample (Id, Name, Price, Description, ImageUrl, CreatedAt)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Products existing WHERE existing.Id = sample.Id);

/* Shiprocket order status reference data supplied for Hyperlocal order filters. */
MERGE dbo.ShiprocketOrderStatuses AS target
USING
(
    VALUES
    (1, N'New'),
    (2, N'Invoiced'),
    (3, N'Ready To Ship'),
    (4, N'Pickup Scheduled'),
    (5, N'Canceled'),
    (6, N'Shipped'),
    (7, N'Delivered'),
    (8, N'ePayment Failed'),
    (9, N'Returned'),
    (10, N'Unmapped'),
    (11, N'Unfulfillable'),
    (12, N'Pickup Queue'),
    (13, N'Pickup Rescheduled'),
    (14, N'Pickup Error'),
    (15, N'RTO Initiated'),
    (16, N'RTO Delivered'),
    (17, N'RTO Acknowledged'),
    (18, N'Cancellation Requested'),
    (19, N'Out for Delivery'),
    (20, N'In Transit'),
    (21, N'Return Pending'),
    (22, N'Return Initiated'),
    (23, N'Return Pickup Queued'),
    (24, N'Return Pickup Error'),
    (25, N'Return In Transit'),
    (26, N'Return Delivered'),
    (27, N'Return Cancelled'),
    (28, N'Return Pickup Generated'),
    (29, N'Return Cancellation Requested'),
    (30, N'Return Pickup Cancelled'),
    (31, N'Return Pickup Rescheduled'),
    (32, N'Return Picked Up'),
    (33, N'Lost'),
    (34, N'Out For Pickup'),
    (35, N'Pickup Exception'),
    (36, N'Undelivered'),
    (37, N'Delivery Delayed'),
    (38, N'Partial Delivered'),
    (39, N'Destroyed'),
    (40, N'Damaged'),
    (41, N'Fulfilled'),
    (42, N'Archived'),
    (43, N'Reached Destination Hub'),
    (44, N'Misrouted'),
    (45, N'RTO_OFD'),
    (46, N'RTO_NDR'),
    (47, N'Return Out For Pickup'),
    (48, N'Return Out For Delivery'),
    (49, N'Return Pickup Exception'),
    (50, N'Return Undelivered'),
    (51, N'Picked Up'),
    (52, N'Self Fulfilled'),
    (53, N'Disposed Off'),
    (54, N'Canceled before Dispatched'),
    (55, N'RTO In-Transit'),
    (57, N'QC Failed'),
    (58, N'Reached Warehouse'),
    (59, N'Custom Cleared'),
    (60, N'In Flight'),
    (61, N'Handover to Courier'),
    (62, N'Booked'),
    (64, N'In Transit Overseas'),
    (65, N'Connection Aligned'),
    (66, N'Reached Overseas Warehouse'),
    (67, N'Custom Cleared Overseas'),
    (68, N'RETURN ACKNOWLEGED'),
    (69, N'Box Packing'),
    (70, N'Pickup Booked'),
    (71, N'DARKSTORE SCHEDULED'),
    (72, N'Allocation in Progress'),
    (81, N'PROCESSED AT WAREHOUSE'),
    (73, N'FC Allocated'),
    (74, N'Picklist Generated'),
    (75, N'Ready to Pack'),
    (76, N'Packed'),
    (80, N'FC MANIFEST GENERATED'),
    (82, N'PACKED EXCEPTION'),
    (83, N'HANDOVER EXCEPTION'),
    (87, N'RTO_LOCK'),
    (88, N'UNTRACEABLE'),
    (89, N'ISSUE_RELATED_TO_THE_RECIPIENT'),
    (90, N'REACHED_BACK_AT_SELLER_CITY')
) AS source (StatusCode, StatusLabel)
ON target.StatusCode = source.StatusCode
WHEN MATCHED THEN UPDATE SET StatusLabel = source.StatusLabel
WHEN NOT MATCHED THEN INSERT (StatusCode, StatusLabel)
    VALUES (source.StatusCode, source.StatusLabel);

/* Mock integration audit rows. These do not call Razorpay or Shiprocket. */
DECLARE @SampleCalls TABLE
(
    ProviderKey VARCHAR(32) NOT NULL,
    HttpMethod VARCHAR(10) NOT NULL,
    UpstreamRoute NVARCHAR(512) NOT NULL,
    StartedAt DATETIMEOFFSET(7) NOT NULL,
    ApiCallId BIGINT NULL
);

INSERT INTO @SampleCalls (ProviderKey, HttpMethod, UpstreamRoute, StartedAt)
VALUES
    ('Razorpay', 'GET', N'/v1/test/sample', '2026-01-15T10:10:00+00:00'),
    ('Shiprocket', 'GET', N'/v1/test/sample', '2026-01-15T10:11:00+00:00');

UPDATE sample
SET ApiCallId = existing.ApiCallId
FROM @SampleCalls AS sample
JOIN dbo.IntegrationApiCalls AS existing
  ON existing.ProviderKey = sample.ProviderKey
 AND existing.HttpMethod = sample.HttpMethod
 AND existing.UpstreamRoute = sample.UpstreamRoute
 AND existing.StartedAt = sample.StartedAt;

DECLARE @InsertedCalls TABLE
(
    ApiCallId BIGINT NOT NULL,
    ProviderKey VARCHAR(32) NOT NULL
);

INSERT INTO dbo.IntegrationApiCalls
    (ProviderKey, HttpMethod, UpstreamRoute, StartedAt, CompletedAt,
     StatusCode, DurationMilliseconds, ErrorCode)
OUTPUT inserted.ApiCallId, inserted.ProviderKey INTO @InsertedCalls (ApiCallId, ProviderKey)
SELECT sample.ProviderKey, sample.HttpMethod, sample.UpstreamRoute, sample.StartedAt,
       DATEADD(SECOND, 1, sample.StartedAt), 200, 125, NULL
FROM @SampleCalls AS sample
WHERE sample.ApiCallId IS NULL;

UPDATE sample
SET ApiCallId = inserted.ApiCallId
FROM @SampleCalls AS sample
JOIN @InsertedCalls AS inserted ON inserted.ProviderKey = sample.ProviderKey;

INSERT INTO dbo.IntegrationApiPayloads
    (ApiCallId, RequestContentType, RequestBody, RequestBodyOmitted,
     ResponseContentType, ResponseBody, ResponseBodyOmitted)
SELECT sample.ApiCallId,
       N'application/json', N'{"test":true}', 0,
       N'application/json', N'{"ok":true,"sample":true}', 0
FROM @SampleCalls AS sample
WHERE NOT EXISTS
(
    SELECT 1 FROM dbo.IntegrationApiPayloads payload
    WHERE payload.ApiCallId = sample.ApiCallId
);

COMMIT TRANSACTION;

SELECT StatusCode, StatusLabel
FROM dbo.ShiprocketOrderStatuses
ORDER BY StatusCode;

/* Confirm the import and show stable IDs for GET /api/products/{id} smoke tests. */
SELECT Id, Name, Price, Description, ImageUrl, CreatedAt
FROM dbo.Products
WHERE Id IN
(
    'a3cfc02b-5fd3-47ef-83f1-512ab1fb8101',
    'a3cfc02b-5fd3-47ef-83f1-512ab1fb8102'
)
ORDER BY Name;

SELECT call.ApiCallId, call.ProviderKey, call.HttpMethod, call.UpstreamRoute,
       call.StartedAt, call.CompletedAt, call.StatusCode,
       call.DurationMilliseconds, call.ErrorCode,
       payload.RequestContentType, payload.RequestBody, payload.RequestBodyOmitted,
       payload.ResponseContentType, payload.ResponseBody, payload.ResponseBodyOmitted
FROM dbo.IntegrationApiCalls AS call
JOIN dbo.IntegrationApiPayloads AS payload ON payload.ApiCallId = call.ApiCallId
WHERE call.UpstreamRoute = N'/v1/test/sample'
ORDER BY call.ProviderKey;
