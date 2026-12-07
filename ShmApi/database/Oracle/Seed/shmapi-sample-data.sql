-- Synthetic development fixtures only. Run after install-shmapi-schema.sql.
-- MERGE keys make repeated runs update the same reserved sample rows.

MERGE INTO "Products" target
USING (
    SELECT HEXTORAW('A1B2C3D4E5F6478899AABBCCDDEEFF01') AS product_id
    FROM dual
) source
ON (target."Id" = source.product_id)
WHEN MATCHED THEN
    UPDATE SET
        target."Name" = 'Sample Test Product',
        target."Price" = 12.50,
        target."Description" = 'Synthetic fixture for local API testing.',
        target."ImageUrl" = NULL
WHEN NOT MATCHED THEN
    INSERT ("Id", "Name", "Price", "Description", "ImageUrl", "CreatedAt")
    VALUES (
        source.product_id,
        'Sample Test Product',
        12.50,
        'Synthetic fixture for local API testing.',
        NULL,
        TO_TIMESTAMP_TZ('2026-01-01 00:00:00 +00:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM')
    );

MERGE INTO "ShiprocketOrderStatuses" target
USING (
    SELECT 1 AS status_code, N'New' AS status_label FROM dual
    UNION ALL
    SELECT 2 AS status_code, N'Invoiced' AS status_label FROM dual
    UNION ALL
    SELECT 3 AS status_code, N'Ready To Ship' AS status_label FROM dual
    UNION ALL
    SELECT 4 AS status_code, N'Pickup Scheduled' AS status_label FROM dual
    UNION ALL
    SELECT 5 AS status_code, N'Canceled' AS status_label FROM dual
    UNION ALL
    SELECT 6 AS status_code, N'Shipped' AS status_label FROM dual
    UNION ALL
    SELECT 7 AS status_code, N'Delivered' AS status_label FROM dual
    UNION ALL
    SELECT 8 AS status_code, N'ePayment Failed' AS status_label FROM dual
    UNION ALL
    SELECT 9 AS status_code, N'Returned' AS status_label FROM dual
    UNION ALL
    SELECT 10 AS status_code, N'Unmapped' AS status_label FROM dual
    UNION ALL
    SELECT 11 AS status_code, N'Unfulfillable' AS status_label FROM dual
    UNION ALL
    SELECT 12 AS status_code, N'Pickup Queue' AS status_label FROM dual
    UNION ALL
    SELECT 13 AS status_code, N'Pickup Rescheduled' AS status_label FROM dual
    UNION ALL
    SELECT 14 AS status_code, N'Pickup Error' AS status_label FROM dual
    UNION ALL
    SELECT 15 AS status_code, N'RTO Initiated' AS status_label FROM dual
    UNION ALL
    SELECT 16 AS status_code, N'RTO Delivered' AS status_label FROM dual
    UNION ALL
    SELECT 17 AS status_code, N'RTO Acknowledged' AS status_label FROM dual
    UNION ALL
    SELECT 18 AS status_code, N'Cancellation Requested' AS status_label FROM dual
    UNION ALL
    SELECT 19 AS status_code, N'Out for Delivery' AS status_label FROM dual
    UNION ALL
    SELECT 20 AS status_code, N'In Transit' AS status_label FROM dual
    UNION ALL
    SELECT 21 AS status_code, N'Return Pending' AS status_label FROM dual
    UNION ALL
    SELECT 22 AS status_code, N'Return Initiated' AS status_label FROM dual
    UNION ALL
    SELECT 23 AS status_code, N'Return Pickup Queued' AS status_label FROM dual
    UNION ALL
    SELECT 24 AS status_code, N'Return Pickup Error' AS status_label FROM dual
    UNION ALL
    SELECT 25 AS status_code, N'Return In Transit' AS status_label FROM dual
    UNION ALL
    SELECT 26 AS status_code, N'Return Delivered' AS status_label FROM dual
    UNION ALL
    SELECT 27 AS status_code, N'Return Cancelled' AS status_label FROM dual
    UNION ALL
    SELECT 28 AS status_code, N'Return Pickup Generated' AS status_label FROM dual
    UNION ALL
    SELECT 29 AS status_code, N'Return Cancellation Requested' AS status_label FROM dual
    UNION ALL
    SELECT 30 AS status_code, N'Return Pickup Cancelled' AS status_label FROM dual
    UNION ALL
    SELECT 31 AS status_code, N'Return Pickup Rescheduled' AS status_label FROM dual
    UNION ALL
    SELECT 32 AS status_code, N'Return Picked Up' AS status_label FROM dual
    UNION ALL
    SELECT 33 AS status_code, N'Lost' AS status_label FROM dual
    UNION ALL
    SELECT 34 AS status_code, N'Out For Pickup' AS status_label FROM dual
    UNION ALL
    SELECT 35 AS status_code, N'Pickup Exception' AS status_label FROM dual
    UNION ALL
    SELECT 36 AS status_code, N'Undelivered' AS status_label FROM dual
    UNION ALL
    SELECT 37 AS status_code, N'Delivery Delayed' AS status_label FROM dual
    UNION ALL
    SELECT 38 AS status_code, N'Partial Delivered' AS status_label FROM dual
    UNION ALL
    SELECT 39 AS status_code, N'Destroyed' AS status_label FROM dual
    UNION ALL
    SELECT 40 AS status_code, N'Damaged' AS status_label FROM dual
    UNION ALL
    SELECT 41 AS status_code, N'Fulfilled' AS status_label FROM dual
    UNION ALL
    SELECT 42 AS status_code, N'Archived' AS status_label FROM dual
    UNION ALL
    SELECT 43 AS status_code, N'Reached Destination Hub' AS status_label FROM dual
    UNION ALL
    SELECT 44 AS status_code, N'Misrouted' AS status_label FROM dual
    UNION ALL
    SELECT 45 AS status_code, N'RTO_OFD' AS status_label FROM dual
    UNION ALL
    SELECT 46 AS status_code, N'RTO_NDR' AS status_label FROM dual
    UNION ALL
    SELECT 47 AS status_code, N'Return Out For Pickup' AS status_label FROM dual
    UNION ALL
    SELECT 48 AS status_code, N'Return Out For Delivery' AS status_label FROM dual
    UNION ALL
    SELECT 49 AS status_code, N'Return Pickup Exception' AS status_label FROM dual
    UNION ALL
    SELECT 50 AS status_code, N'Return Undelivered' AS status_label FROM dual
    UNION ALL
    SELECT 51 AS status_code, N'Picked Up' AS status_label FROM dual
    UNION ALL
    SELECT 52 AS status_code, N'Self Fulfilled' AS status_label FROM dual
    UNION ALL
    SELECT 53 AS status_code, N'Disposed Off' AS status_label FROM dual
    UNION ALL
    SELECT 54 AS status_code, N'Canceled before Dispatched' AS status_label FROM dual
    UNION ALL
    SELECT 55 AS status_code, N'RTO In-Transit' AS status_label FROM dual
    UNION ALL
    SELECT 57 AS status_code, N'QC Failed' AS status_label FROM dual
    UNION ALL
    SELECT 58 AS status_code, N'Reached Warehouse' AS status_label FROM dual
    UNION ALL
    SELECT 59 AS status_code, N'Custom Cleared' AS status_label FROM dual
    UNION ALL
    SELECT 60 AS status_code, N'In Flight' AS status_label FROM dual
    UNION ALL
    SELECT 61 AS status_code, N'Handover to Courier' AS status_label FROM dual
    UNION ALL
    SELECT 62 AS status_code, N'Booked' AS status_label FROM dual
    UNION ALL
    SELECT 64 AS status_code, N'In Transit Overseas' AS status_label FROM dual
    UNION ALL
    SELECT 65 AS status_code, N'Connection Aligned' AS status_label FROM dual
    UNION ALL
    SELECT 66 AS status_code, N'Reached Overseas Warehouse' AS status_label FROM dual
    UNION ALL
    SELECT 67 AS status_code, N'Custom Cleared Overseas' AS status_label FROM dual
    UNION ALL
    SELECT 68 AS status_code, N'RETURN ACKNOWLEGED' AS status_label FROM dual
    UNION ALL
    SELECT 69 AS status_code, N'Box Packing' AS status_label FROM dual
    UNION ALL
    SELECT 70 AS status_code, N'Pickup Booked' AS status_label FROM dual
    UNION ALL
    SELECT 71 AS status_code, N'DARKSTORE SCHEDULED' AS status_label FROM dual
    UNION ALL
    SELECT 72 AS status_code, N'Allocation in Progress' AS status_label FROM dual
    UNION ALL
    SELECT 81 AS status_code, N'PROCESSED AT WAREHOUSE' AS status_label FROM dual
    UNION ALL
    SELECT 73 AS status_code, N'FC Allocated' AS status_label FROM dual
    UNION ALL
    SELECT 74 AS status_code, N'Picklist Generated' AS status_label FROM dual
    UNION ALL
    SELECT 75 AS status_code, N'Ready to Pack' AS status_label FROM dual
    UNION ALL
    SELECT 76 AS status_code, N'Packed' AS status_label FROM dual
    UNION ALL
    SELECT 80 AS status_code, N'FC MANIFEST GENERATED' AS status_label FROM dual
    UNION ALL
    SELECT 82 AS status_code, N'PACKED EXCEPTION' AS status_label FROM dual
    UNION ALL
    SELECT 83 AS status_code, N'HANDOVER EXCEPTION' AS status_label FROM dual
    UNION ALL
    SELECT 87 AS status_code, N'RTO_LOCK' AS status_label FROM dual
    UNION ALL
    SELECT 88 AS status_code, N'UNTRACEABLE' AS status_label FROM dual
    UNION ALL
    SELECT 89 AS status_code, N'ISSUE_RELATED_TO_THE_RECIPIENT' AS status_label FROM dual
    UNION ALL
    SELECT 90 AS status_code, N'REACHED_BACK_AT_SELLER_CITY' AS status_label FROM dual
) source
ON (target."StatusCode" = source.status_code)
WHEN MATCHED THEN UPDATE SET target."StatusLabel" = source.status_label
WHEN NOT MATCHED THEN INSERT ("StatusCode", "StatusLabel")
VALUES (source.status_code, source.status_label);

MERGE INTO INTEGRATION_API_CALLS target
USING (
    SELECT -900000000000001 AS api_call_id
    FROM dual
) source
ON (target.API_CALL_ID = source.api_call_id)
WHEN MATCHED THEN
    UPDATE SET
        target.PROVIDER_KEY = 'TEST_FIXTURE',
        target.HTTP_METHOD = 'POST',
        target.UPSTREAM_ROUTE = 'test/sample',
        target.STARTED_AT = TO_TIMESTAMP_TZ('2026-01-01 00:00:00 +00:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM'),
        target.COMPLETED_AT = TO_TIMESTAMP_TZ('2026-01-01 00:00:00 +00:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM'),
        target.STATUS_CODE = 200,
        target.DURATION_MILLISECONDS = 5,
        target.ERROR_CODE = NULL
WHEN NOT MATCHED THEN
    INSERT (
        API_CALL_ID,
        PROVIDER_KEY,
        HTTP_METHOD,
        UPSTREAM_ROUTE,
        STARTED_AT,
        COMPLETED_AT,
        STATUS_CODE,
        DURATION_MILLISECONDS,
        ERROR_CODE
    )
    VALUES (
        source.api_call_id,
        'TEST_FIXTURE',
        'POST',
        'test/sample',
        TO_TIMESTAMP_TZ('2026-01-01 00:00:00 +00:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM'),
        TO_TIMESTAMP_TZ('2026-01-01 00:00:00 +00:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM'),
        200,
        5,
        NULL
    );

MERGE INTO INTEGRATION_API_PAYLOADS target
USING (
    SELECT -900000000000001 AS api_call_id
    FROM dual
) source
ON (target.API_CALL_ID = source.api_call_id)
WHEN MATCHED THEN
    UPDATE SET
        target.REQUEST_CONTENT_TYPE = 'application/json',
        target.REQUEST_BODY = TO_CLOB('{"sample":"test-fixture","order_id":"sample-order-001"}'),
        target.REQUEST_BODY_OMITTED = 'N',
        target.RESPONSE_CONTENT_TYPE = 'application/json',
        target.RESPONSE_BODY = TO_CLOB('{"status":"ok","example":true}'),
        target.RESPONSE_BODY_OMITTED = 'N'
WHEN NOT MATCHED THEN
    INSERT (
        API_CALL_ID,
        REQUEST_CONTENT_TYPE,
        REQUEST_BODY,
        REQUEST_BODY_OMITTED,
        RESPONSE_CONTENT_TYPE,
        RESPONSE_BODY,
        RESPONSE_BODY_OMITTED
    )
    VALUES (
        source.api_call_id,
        'application/json',
        TO_CLOB('{"sample":"test-fixture","order_id":"sample-order-001"}'),
        'N',
        'application/json',
        TO_CLOB('{"status":"ok","example":true}'),
        'N'
    );

COMMIT;
