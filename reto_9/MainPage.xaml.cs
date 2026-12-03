using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Reto9
{
    public partial class MainPage : ContentPage
    {
        const string RadiusKey = "radius_km";
        static readonly HttpClient Http = CreateClient();

        static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Reto9-MAUI/1.0");
            return c;
        }

        public MainPage()
        {
            InitializeComponent();
            RadiusSlider.Value = Preferences.Get(RadiusKey, 2.0);
            UpdateLabel();
        }

        void UpdateLabel() =>
            RadiusLabel.Text = $"Radio: {Math.Round(RadiusSlider.Value, 1)} km";

        void OnRadiusChanged(object? sender, ValueChangedEventArgs e)
        {
            Preferences.Set(RadiusKey, Math.Round(e.NewValue, 1));
            UpdateLabel();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            await SearchAsync();
        }

        async void OnSearchClicked(object? sender, EventArgs e) => await SearchAsync();

        async Task SearchAsync()
        {
            try
            {
                var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
                if (status != PermissionStatus.Granted)
                {
                    await DisplayAlert("Permiso", "Se requiere el permiso de ubicación.", "OK");
                    return;
                }

                StatusLabel.Text = "Obteniendo ubicación...";
                Location? loc = null;
                try
                {
                    loc = await Geolocation.Default.GetLocationAsync(
                        new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)));
                }
                catch (Exception) { }
                loc ??= await Geolocation.Default.GetLastKnownLocationAsync();
                if (loc == null)
                {
                    loc = new Location(4.711, -74.072);
                    StatusLabel.Text = "Sin GPS: usando ubicación por defecto. Configure la ubicación del emulador.";
                }

                double km = Preferences.Get(RadiusKey, 2.0);
                var pois = new List<Poi>();
                string poiError = "";
                StatusLabel.Text = "Buscando puntos de interés...";
                try
                {
                    pois = await GetPoisAsync(loc.Latitude, loc.Longitude, km * 1000);
                }
                catch (Exception ex)
                {
                    poiError = ex.Message;
                }

                MapView.Source = new HtmlWebViewSource
                {
                    BaseUrl = "https://www.openstreetmap.org/",
                    Html = BuildHtml(loc.Latitude, loc.Longitude, km, pois)
                };
                StatusLabel.Text = poiError.Length > 0
                    ? "Error al buscar puntos: " + poiError
                    : $"{pois.Count} puntos encontrados ({loc.Latitude:0.0000}, {loc.Longitude:0.0000})";
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", ex.Message, "OK");
            }
        }

        record Poi(string Name, double Lat, double Lon, string Type);

        async Task<List<Poi>> GetPoisAsync(double lat, double lon, double meters)
        {
            var inv = CultureInfo.InvariantCulture;
            string around = $"(around:{meters.ToString("0", inv)},{lat.ToString(inv)},{lon.ToString(inv)})";
            string query = "[out:json][timeout:25];(" +
                $"nwr[\"amenity\"=\"hospital\"]{around};" +
                $"nwr[\"amenity\"=\"pharmacy\"]{around};" +
                $"nwr[\"tourism\"~\"attraction|museum|viewpoint\"]{around};" +
                ");out center 100;";

            string[] servers =
            {
                "https://overpass-api.de/api/interpreter",
                "https://overpass.kumi.systems/api/interpreter",
                "https://overpass.private.coffee/api/interpreter"
            };

            string? json = null;
            Exception? last = null;
            foreach (var server in servers)
            {
                try
                {
                    using var resp = await Http.PostAsync(server,
                        new FormUrlEncodedContent(new Dictionary<string, string> { ["data"] = query }));
                    resp.EnsureSuccessStatusCode();
                    json = await resp.Content.ReadAsStringAsync();
                    break;
                }
                catch (Exception ex)
                {
                    last = ex;
                }
            }
            if (json == null)
                throw new Exception("No se pudo conectar a internet o al servidor de mapas: " + last?.Message);

            using var doc = JsonDocument.Parse(json);

            var list = new List<Poi>();
            foreach (var el in doc.RootElement.GetProperty("elements").EnumerateArray())
            {
                if (!el.TryGetProperty("tags", out var tags) ||
                    !tags.TryGetProperty("name", out var nameEl)) continue;

                double pLat, pLon;
                if (el.TryGetProperty("lat", out var la) && el.TryGetProperty("lon", out var lo))
                {
                    pLat = la.GetDouble(); pLon = lo.GetDouble();
                }
                else if (el.TryGetProperty("center", out var c))
                {
                    pLat = c.GetProperty("lat").GetDouble(); pLon = c.GetProperty("lon").GetDouble();
                }
                else continue;

                string type = tags.TryGetProperty("amenity", out var a) ? a.GetString() ?? ""
                            : tags.TryGetProperty("tourism", out var t) ? t.GetString() ?? "" : "";
                list.Add(new Poi(nameEl.GetString() ?? "", pLat, pLon, type));
            }
            return list;
        }

        static string BuildHtml(double lat, double lon, double km, List<Poi> pois)
        {
            var inv = CultureInfo.InvariantCulture;
            string ll = $"{lat.ToString(inv)},{lon.ToString(inv)}";
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html><head><meta name='viewport' content='width=device-width,initial-scale=1'>")
              .Append("<link rel='stylesheet' href='https://unpkg.com/leaflet@1.9.4/dist/leaflet.css'/>")
              .Append("<script src='https://unpkg.com/leaflet@1.9.4/dist/leaflet.js'></script>")
              .Append("<style>html,body,#map{height:100%;margin:0}</style></head><body><div id='map'></div><script>")
              .Append($"var map=L.map('map').setView([{ll}],14);")
              .Append("L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png',{maxZoom:19,attribution:'&copy; OpenStreetMap'}).addTo(map);")
              .Append($"L.marker([{ll}]).addTo(map).bindPopup('Mi posición');")
              .Append($"var c=L.circle([{ll}],{{radius:{(km * 1000).ToString("0", inv)}}}).addTo(map);map.fitBounds(c.getBounds());");
            foreach (var p in pois)
            {
                string label = WebUtility.HtmlEncode(p.Name) + " (" + WebUtility.HtmlEncode(p.Type) + ")";
                string js = JsonSerializer.Serialize(label);
                sb.Append($"L.marker([{p.Lat.ToString(inv)},{p.Lon.ToString(inv)}]).addTo(map).bindPopup({js}).bindTooltip({js});");
            }
            sb.Append("</script></body></html>");
            return sb.ToString();
        }
    }
}
