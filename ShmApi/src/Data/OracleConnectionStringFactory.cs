using System.Data.Common;

namespace ShmApi.Data;

public static class OracleConnectionStringFactory
{
    public static string Build(IConfiguration configuration)
    {
        var host = configuration["Oracle:Host"];
        var port = configuration.GetValue<int?>("Oracle:Port") ?? 1521;
        var serviceName = configuration["Oracle:ServiceName"];
        var sid = configuration["Oracle:Sid"];
        var username = configuration["Oracle:Username"];
        var password = configuration["Oracle:Password"];
        var hasServiceName = !string.IsNullOrWhiteSpace(serviceName);
        var hasSid = !string.IsNullOrWhiteSpace(sid);

        if (string.IsNullOrWhiteSpace(host) ||
            port is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            hasServiceName == hasSid)
        {
            throw new InvalidOperationException(
                "Configure Oracle:Host, Oracle:Port, Oracle:Username, Oracle:Password, and exactly one of Oracle:ServiceName or Oracle:Sid.");
        }

        var dataSource = hasServiceName
            ? $"//{host}:{port}/{serviceName}"
            : $"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST={host})(PORT={port}))(CONNECT_DATA=(SID={sid})))";
        var connectionString = new DbConnectionStringBuilder
        {
            ["User Id"] = username,
            ["Password"] = password,
            ["Data Source"] = dataSource
        };
        return connectionString.ConnectionString;
    }
}
