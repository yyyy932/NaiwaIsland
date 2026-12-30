using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net;
using System.Net.Http;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

sealed partial class NaiwaIsland
{
    static readonly HttpClient locationClient = new HttpClient { Timeout = TimeSpan.FromSeconds(7) };
    Label addressLabel, locationLabel, purityLabel;
    Button refreshLocation;
    int locationRequest;
    bool locationBusy;

    void InitializeLocation()
    {
        addressLabel = MakeLocationLabel(47, 18, FontStyle.Bold);
        locationLabel = MakeLocationLabel(77, 15, FontStyle.Regular);
        purityLabel = MakeLocationLabel(108, 14, FontStyle.Regular);
        refreshLocation = MakeButton("刷新", 267, 132, 66, 27, delegate { QueryLocation(); });
        refreshLocation.BackColor = SoundBackground;
        refreshLocation.ForeColor = SoundInk;
        ((PillButton)refreshLocation).WarmPalette = true;
    }

    Label MakeLocationLabel(int y, float points, FontStyle style)
    {
        var label = new Label {
            Bounds = new Rectangle(Px(18), Px(y), Px(316), Px(25)),
            BackColor = SoundBackground, ForeColor = SoundInk,
            Font = new Font("Microsoft YaHei UI", points * scale, style, GraphicsUnit.Pixel),
            AutoEllipsis = true
        };
        Controls.Add(label);
        return label;
    }

    void SetLocationView(bool value)
    {
        locationView = value;
        if (!value) locationRequest++;
        else
        {
            addressLabel.Text = "公网 IP";
            locationLabel.Text = "正在查询…";
            if (testOutput == null) QueryLocation();
        }
        SyncControls();
        Invalidate();
    }

    void SyncLocationControls(bool visible)
    {
        addressLabel.Visible = locationLabel.Visible = purityLabel.Visible = visible;
        refreshLocation.Visible = visible && height >= 162;
        refreshLocation.Enabled = !locationBusy;
    }

    async void QueryLocation()
    {
        int request = ++locationRequest;
        locationBusy = true;
        addressLabel.Text = "公网 IP";
        locationLabel.Text = "正在查询…";
        purityLabel.Text = "";
        refreshLocation.Enabled = false;
        try
        {
            // The legacy desktop target otherwise negotiates using its older TLS defaults.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            byte[] payload = await locationClient.GetByteArrayAsync("https://my.ippure.com/v1/info");
            IpPureResult result;
            using (var data = new MemoryStream(payload))
                result = (IpPureResult)new DataContractJsonSerializer(typeof(IpPureResult)).ReadObject(data);
            IPAddress address;
            if (result == null || !IPAddress.TryParse(result.Ip, out address)) throw new FormatException();
            if (!IsDisposed && locationView && request == locationRequest)
            {
                addressLabel.Text = address.ToString();
                var parts = new[] { result.Country, result.Region, result.City }
                    .Where(part => !String.IsNullOrWhiteSpace(part))
                    .Select(part => part.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
                string location = String.Join(" · ", parts);
                locationLabel.Text = location.Length == 0 ? "归属地暂无数据" : location;
                int? risk = result.FraudScore;
                purityLabel.Text = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                    risk.HasValue && risk.Value >= 0 && risk.Value <= 100
                    ? "IP 纯净度 · 风险 " + risk.Value + "/100（越低越纯净）"
                    : "IP 纯净度 · 暂无评分";
            }
        }
        catch (HttpRequestException) { ShowLocationError(request); }
        catch (OperationCanceledException) { ShowLocationError(request); }
        catch (FormatException) { ShowLocationError(request); }
        catch (SerializationException) { ShowLocationError(request); }
        finally
        {
            if (!IsDisposed && request == locationRequest)
            {
                locationBusy = false;
                refreshLocation.Enabled = true;
            }
        }
    }

    [DataContract]
    sealed class IpPureResult
    {
        [DataMember(Name = "ip")] public string Ip { get; set; }
        [DataMember(Name = "country")] public string Country { get; set; }
        [DataMember(Name = "region")] public string Region { get; set; }
        [DataMember(Name = "city")] public string City { get; set; }
        [DataMember(Name = "fraudScore")] public int? FraudScore { get; set; }
    }

    void ShowLocationError(int request)
    {
        if (!IsDisposed && locationView && request == locationRequest)
            locationLabel.Text = "暂时无法查询，点刷新重试";
    }

    void PaintLocation(Graphics g)
    {
        using (var brush = new SolidBrush(SoundBackground)) g.FillRectangle(brush, 0, 0, width, height);
        using (var edge = Rounded(width - 1, height - 1, Math.Min(23, (height - 1) / 2)))
        using (var pen = new Pen(Color.FromArgb(179, 137, 62))) g.DrawPath(pen, edge);
        PaintWarmHeader(g,"IP 位置");
    }

    static void PaintLocationPin(Graphics g, float x, float y, float scale, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(scale, scale);
        using (var pen = new Pen(color, 1.4f))
        using (var pin = new GraphicsPath())
        {
            pin.AddBezier(0, 8, -2, 5, -6, 1, -6, -2);
            pin.AddBezier(-6, -2, -6, -10, 6, -10, 6, -2);
            pin.AddBezier(6, -2, 6, 1, 2, 5, 0, 8);
            pin.CloseFigure();
            g.DrawPath(pen, pin);
            g.DrawEllipse(pen, -1.9f, -4.3f, 3.8f, 3.8f);
        }
        g.Restore(state);
    }
}
