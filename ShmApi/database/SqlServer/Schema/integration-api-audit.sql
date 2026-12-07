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
