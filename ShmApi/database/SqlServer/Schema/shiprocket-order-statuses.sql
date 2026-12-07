SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.ShiprocketOrderStatuses', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ShiprocketOrderStatuses
    (
        StatusCode SMALLINT NOT NULL
            CONSTRAINT PK_ShiprocketOrderStatuses PRIMARY KEY,
        StatusLabel NVARCHAR(100) NOT NULL
    );
END;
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


COMMIT TRANSACTION;
