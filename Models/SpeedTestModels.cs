namespace NetPulse.Models;

public enum TestPhase
{
    Idle,
    Ping,
    Download,
    Upload,
    Completed,
    Cancelled,
    Error
}

public sealed record NetworkInfo(
    string IpAddress,
    string City,
    string Country,
    string Isp,
    string ServerLabel
);

public sealed record SpeedProgress(
    TestPhase Phase,
    double CurrentMbps,
    double PhaseProgress,
    double PingMs,
    double JitterMs,
    double? DownloadMbps,
    double? UploadMbps,
    string StatusText
);

public sealed record SpeedTestRecord(
    DateTime Timestamp,
    double PingMs,
    double JitterMs,
    double DownloadMbps,
    double UploadMbps,
    string ServerLabel,
    string Isp
)
{
    public string FormattedTime => Timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string FormattedDownload => $"{DownloadMbps:F1} Mbps";
    public string FormattedUpload => $"{UploadMbps:F1} Mbps";
    public string FormattedPing => $"{PingMs:F0} ms";
}
