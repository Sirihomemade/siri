# Hyperlocal

The order-list request demonstrates the `filter_by=status` and `filter=6`
query parameters. The status code and label reference data is seeded in the
`ShiprocketOrderStatuses` table by the SQL Server and Oracle database scripts.

Hyperlocal custom orders include delivery `longitude`, `latitude`, and
`shipping_method: HL`. The order body uses a real configured pickup location
and sample customer/product values. Set `allowDirectShiprocketWrites=true`
before sending it to Shiprocket.
