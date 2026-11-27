using System.ComponentModel;
using System.Diagnostics;
using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using Guardian.Core;

namespace Guardian.Network;

public sealed class NetworkSensor : INetworkSensor
{
    private const int MaxTableBytes = 16 * 1024 * 1024;
    private const uint BufferTooSmall = 122;

    private static readonly string[] TcpStates =
    [
        "—", "Cerrada", "Escucha", "SYN enviado", "SYN recibido", "Establecida", "FIN espera 1",
        "FIN espera 2", "Cierre pendiente", "Cerrándose", "Último ACK", "Espera temporal", "Eliminación"
    ];

    public SensorResult<IReadOnlyList<ConnectionObservation>> Read(CancellationToken cancellationToken)
    {
        var beforeTables = DateTimeOffset.UtcNow;
        var connections = new List<ConnectionObservation>();
        var failures = new List<string>();
        foreach (var (tcp, ipv6) in new[] { (true, false), (true, true), (false, false), (false, true) })
        {
            cancellationToken.ThrowIfCancellationRequested();
            string label = (tcp ? "TCP" : "UDP") + (ipv6 ? "v6" : "v4");
            var table = ReadTable(tcp, ipv6, out var error);
            if (table is null || !AppendRows(table, tcp, ipv6, connections, cancellationToken))
                failures.Add(error == 0 ? $"{label} (tabla inválida)" : $"{label} ({error})");
        }

        var identities = new Dictionary<int, DateTimeOffset?>();
        for (int i = 0; i < connections.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var connection = connections[i];
            if (!identities.TryGetValue(connection.Pid, out var started))
                identities[connection.Pid] = started = GetStart(connection.Pid);
            connections[i] = connection with { OwnerStartedUtc = started <= beforeTables ? started : null };
        }

        return new(connections, failures.Count switch
        {
            0 => SensorState.Available,
            4 => SensorState.Unavailable,
            _ => SensorState.Partial
        }, "Windows · IP Helper", failures.Count > 0 ? string.Join(", ", failures) : null);
    }

    private static DateTimeOffset? GetStart(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            using var owner = Process.GetProcessById(pid);
            return owner.StartTime.ToUniversalTime();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    private static byte[]? ReadTable(bool tcp, bool ipv6, out uint error)
    {
        int size = 0;
        error = Query(null, ref size, tcp, ipv6);
        for (int attempt = 0; attempt < 3 && error == BufferTooSmall && size is >= 4 and <= MaxTableBytes; attempt++)
        {
            var table = new byte[size];
            error = Query(table, ref size, tcp, ipv6);
            if (error == 0) return table;
        }
        return null;
    }

    private static uint Query(byte[]? table, ref int size, bool tcp, bool ipv6)
    {
        int family = ipv6 ? 23 : 2;
        return tcp
            ? GetExtendedTcpTable(table, ref size, false, family, 5, 0)
            : GetExtendedUdpTable(table, ref size, false, family, 1, 0);
    }

    private static bool AppendRows(byte[] table, bool tcp, bool ipv6, List<ConnectionObservation> output,
        CancellationToken cancellationToken)
    {
        int rowSize = (tcp, ipv6) switch { (true, true) => 56, (true, false) => 24, (false, true) => 28, _ => 12 };
        int count = BinaryPrimitives.ReadInt32LittleEndian(table);
        if (count < 0 || count > (table.Length - 4) / rowSize) return false;
        var protocol = (tcp ? "TCP" : "UDP") + (ipv6 ? "v6" : "v4");

        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = table.AsSpan(4 + i * rowSize, rowSize);
            int pid = BinaryPrimitives.ReadInt32LittleEndian(row[^4..]);
            var local = ReadEndpoint(row[(tcp && !ipv6 ? 4 : 0)..], ipv6);
            int state = tcp ? BinaryPrimitives.ReadInt32LittleEndian(row[(ipv6 ? 48 : 0)..]) : 0;
            string? remote = tcp && state != 2 ? ReadEndpoint(row[(ipv6 ? 24 : 12)..], ipv6).ToString() : null;
            string? stateText = !tcp ? null : state >= 0 && state < TcpStates.Length ? TcpStates[state] : state.ToString();
            output.Add(new(pid, protocol, local.ToString(), remote, stateText));
        }
        return true;
    }

    private static IPEndPoint ReadEndpoint(ReadOnlySpan<byte> row, bool ipv6)
    {
        var address = ipv6
            ? new IPAddress(row[..16], BinaryPrimitives.ReadUInt32LittleEndian(row[16..]))
            : new IPAddress(row[..4]);
        int port = BinaryPrimitives.ReadUInt16BigEndian(row[(ipv6 ? 20 : 4)..]);
        return new IPEndPoint(address, port);
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetExtendedTcpTable([Out] byte[]? table, ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetExtendedUdpTable([Out] byte[]? table, ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);
}
