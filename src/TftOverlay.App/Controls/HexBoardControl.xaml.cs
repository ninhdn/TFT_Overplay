using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using TftOverlay.App.Helpers;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.App.Controls;

public partial class HexBoardControl : UserControl
{
    private const int Rows = 4;
    private const int Cols = 7;
    private const double HexRadius = 23.0;

    public HexBoardControl()
    {
        InitializeComponent();
        RenderEmptyBoard();
    }

    public void RenderBoard(
        IReadOnlyList<CompUnit> units,
        StaticCatalog? catalog,
        IconCacheService? iconCache)
    {
        BoardCanvas.Children.Clear();

        var champByApi = catalog?.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, ChampionInfo>(StringComparer.OrdinalIgnoreCase);
        var itemByApi = catalog?.CompletedItems.ToDictionary(i => i.ApiName, i => i, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, ItemInfo>(StringComparer.OrdinalIgnoreCase);

        var unitMap = new Dictionary<(int Row, int Col), CompUnit>();
        foreach (var u in units)
        {
            var r = Math.Clamp(u.Row, 0, Rows - 1);
            var c = Math.Clamp(u.Col, 0, Cols - 1);
            unitMap[(r, c)] = u;
        }

        var hexW = Math.Sqrt(3) * HexRadius; // ~39.8
        var stepX = hexW + 5;
        var stepY = HexRadius * 1.5 + 5;
        const double startX = 28;
        const double startY = 28;

        for (var r = 0; r < Rows; r++)
        {
            var rowOffset = (r % 2 == 1) ? stepX * 0.5 : 0;
            for (var c = 0; c < Cols; c++)
            {
                var cx = startX + c * stepX + rowOffset;
                var cy = startY + r * stepY;

                unitMap.TryGetValue((r, c), out var unit);
                ChampionInfo? champ = null;
                if (unit != null)
                {
                    champByApi.TryGetValue(unit.ChampionApiName, out champ);
                }

                var strokeBrush = unit == null
                    ? new SolidColorBrush(Color.FromRgb(42, 56, 78))
                    : GetCostBrush(champ?.Cost ?? 2);

                var fillBrush = unit == null
                    ? new SolidColorBrush(Color.FromRgb(18, 25, 36))
                    : new SolidColorBrush(Color.FromRgb(28, 39, 56));

                var hex = new Polygon
                {
                    Points = BuildHexPoints(cx, cy, HexRadius),
                    Fill = fillBrush,
                    Stroke = strokeBrush,
                    StrokeThickness = unit == null ? 1.2 : 2.2
                };

                if (unit != null)
                {
                    var tooltipText = BuildTooltip(unit, champ, itemByApi);
                    hex.ToolTip = tooltipText;
                }

                BoardCanvas.Children.Add(hex);

                if (unit != null)
                {
                    // Champion portrait clipped inside hex-ish circle
                    var img = new Image
                    {
                        Width = 34,
                        Height = 34,
                        Stretch = Stretch.UniformToFill,
                        Clip = new EllipseGeometry(new Point(17, 17), 16, 16),
                        ToolTip = hex.ToolTip
                    };
                    Canvas.SetLeft(img, cx - 17);
                    Canvas.SetTop(img, cy - 17);
                    BoardCanvas.Children.Add(img);

                    var fallbackText = new TextBlock
                    {
                        Text = ShortName(champ?.Name ?? unit.ChampionApiName),
                        Foreground = Brushes.White,
                        FontSize = 9,
                        FontWeight = FontWeights.SemiBold,
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(fallbackText, cx - 15);
                    Canvas.SetTop(fallbackText, cy - 6);
                    BoardCanvas.Children.Add(fallbackText);

                    if (champ != null)
                    {
                        _ = LoadImageIntoAsync(img, fallbackText, champ.LocalIconPath, champ.IconUrl, iconCache, 64);
                    }

                    // Star indicator
                    if (unit.TargetStars >= 3)
                    {
                        var starBadge = new Border
                        {
                            Background = new SolidColorBrush(Color.FromRgb(20, 15, 5)),
                            BorderBrush = new SolidColorBrush(Color.FromRgb(245, 185, 66)),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(3),
                            Padding = new Thickness(2, 0, 2, 0),
                            IsHitTestVisible = false,
                            Child = new TextBlock
                            {
                                Text = "★★★",
                                FontSize = 7.5,
                                Foreground = new SolidColorBrush(Color.FromRgb(245, 185, 66)),
                                FontWeight = FontWeights.Bold
                            }
                        };
                        Canvas.SetLeft(starBadge, cx - 14);
                        Canvas.SetTop(starBadge, cy - 24);
                        BoardCanvas.Children.Add(starBadge);
                    }

                    // Small item icons below portrait
                    if (unit.RecommendedItems.Count > 0)
                    {
                        var itemsPanel = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            IsHitTestVisible = false
                        };
                        foreach (var itemApi in unit.RecommendedItems.Take(3))
                        {
                            itemByApi.TryGetValue(itemApi, out var itemInfo);
                            var itemBorder = new Border
                            {
                                Width = 12,
                                Height = 12,
                                Margin = new Thickness(0.5, 0, 0.5, 0),
                                BorderBrush = new SolidColorBrush(Color.FromRgb(245, 185, 66)),
                                BorderThickness = new Thickness(0.8),
                                Background = new SolidColorBrush(Color.FromRgb(14, 19, 27))
                            };
                            var itemImg = new Image { Stretch = Stretch.UniformToFill };
                            itemBorder.Child = itemImg;
                            itemsPanel.Children.Add(itemBorder);

                            if (itemInfo != null)
                            {
                                _ = LoadImageIntoAsync(itemImg, null, itemInfo.LocalIconPath, itemInfo.IconUrl, iconCache, 28);
                            }
                        }

                        var offsetX = unit.RecommendedItems.Take(3).Count() * 6.5;
                        Canvas.SetLeft(itemsPanel, cx - offsetX);
                        Canvas.SetTop(itemsPanel, cy + 9);
                        BoardCanvas.Children.Add(itemsPanel);
                    }
                }
            }
        }
    }

    private void RenderEmptyBoard()
    {
        RenderBoard([], null, null);
    }

    private static async Task LoadImageIntoAsync(
        Image target,
        UIElement? hideWhenLoaded,
        string? localPath,
        string? iconUrl,
        IconCacheService? iconCache,
        int decodeWidth)
    {
        var source = await BitmapCacheHelper.GetOrFetchAsync(localPath, iconUrl, iconCache, decodeWidth);
        if (source != null)
        {
            await target.Dispatcher.InvokeAsync(() =>
            {
                target.Source = source;
                if (hideWhenLoaded != null)
                {
                    hideWhenLoaded.Visibility = Visibility.Collapsed;
                }
            });
        }
    }

    private static PointCollection BuildHexPoints(double cx, double cy, double r)
    {
        var pts = new PointCollection(6);
        for (var i = 0; i < 6; i++)
        {
            var angleRad = Math.PI / 180.0 * (60 * i - 30);
            pts.Add(new Point(cx + r * Math.Cos(angleRad), cy + r * Math.Sin(angleRad)));
        }
        return pts;
    }

    private static SolidColorBrush GetCostBrush(int cost) => cost switch
    {
        1 => new SolidColorBrush(Color.FromRgb(126, 139, 153)),
        2 => new SolidColorBrush(Color.FromRgb(34, 197, 94)),
        3 => new SolidColorBrush(Color.FromRgb(59, 130, 246)),
        4 => new SolidColorBrush(Color.FromRgb(192, 38, 211)),
        _ => new SolidColorBrush(Color.FromRgb(245, 158, 11))
    };

    private static string ShortName(string name)
    {
        var clean = name.Trim();
        return clean.Length <= 4 ? clean : clean[..4];
    }

    private static string BuildTooltip(
        CompUnit unit,
        ChampionInfo? champ,
        Dictionary<string, ItemInfo> itemByApi)
    {
        var title = champ != null
            ? $"{champ.Name} ({champ.Cost} vàng) — {string.Join(" / ", champ.Traits)}"
            : unit.ChampionApiName;

        if (unit.RecommendedItems.Count == 0) return title;

        var itemNames = unit.RecommendedItems
            .Select(api => itemByApi.TryGetValue(api, out var info) ? info.Name : api);
        return $"{title}\nĐồ chuẩn: {string.Join(", ", itemNames)}";
    }
}
