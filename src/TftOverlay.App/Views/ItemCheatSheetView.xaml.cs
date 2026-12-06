using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TftOverlay.App.Helpers;
using TftOverlay.App.ViewModels;
using TftOverlay.Core.Models;

namespace TftOverlay.App.Views;

public partial class ItemCheatSheetView : UserControl
{
    private OverlayAppState? _state;
    private string? _selectedComponentApi;
    private bool _isRendered;

    public event Action<MetaComp>? CompSelected;

    public ItemCheatSheetView()
    {
        InitializeComponent();
    }

    public void BindState(OverlayAppState state)
    {
        _state = state;
        _isRendered = false;
        if (Visibility == Visibility.Visible)
        {
            RefreshData();
        }
    }

    public void EnsureRendered()
    {
        if (!_isRendered)
        {
            RefreshData();
        }
    }

    public void RefreshData()
    {
        if (Visibility != Visibility.Visible)
        {
            _isRendered = false;
            return;
        }
        _isRendered = true;
        BaseComponentsPanel.Children.Clear();
        RecipesPanel.Children.Clear();

        if (_state == null || _state.Catalog.BaseComponents.Count == 0)
        {
            RecipesPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có dữ liệu trang bị. Hãy đồng bộ Patch ở tab Cài đặt.",
                Foreground = (Brush)FindResource("TextMutedBrush"),
                FontSize = 12,
                Margin = new Thickness(4)
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(_selectedComponentApi) ||
            !_state.Catalog.BaseComponents.Any(b => b.ApiName.Equals(_selectedComponentApi, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedComponentApi = _state.Catalog.BaseComponents[0].ApiName;
        }

        foreach (var compItem in _state.Catalog.BaseComponents)
        {
            var isSelected = compItem.ApiName.Equals(_selectedComponentApi, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Width = 72,
                Margin = new Thickness(2),
                Padding = new Thickness(4, 5, 4, 5),
                Background = isSelected
                    ? new SolidColorBrush(Color.FromRgb(42, 54, 74))
                    : new SolidColorBrush(Color.FromRgb(17, 23, 34)),
                BorderBrush = isSelected
                    ? (Brush)FindResource("AccentGoldBrush")
                    : (Brush)FindResource("BorderBrushSubtle"),
                BorderThickness = new Thickness(isSelected ? 1.5 : 1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = compItem.Name
            };

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var img = new Image { Width = 26, Height = 26, Margin = new Thickness(0, 0, 0, 3) };
            stack.Children.Add(img);
            stack.Children.Add(new TextBlock
            {
                Text = ShortLabel(compItem.Name),
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                FontSize = 9.5,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            btn.Content = stack;

            btn.Click += (_, _) =>
            {
                _selectedComponentApi = compItem.ApiName;
                RefreshData();
            };

            BaseComponentsPanel.Children.Add(btn);
            _ = LoadImageAsync(img, compItem.LocalIconPath, compItem.IconUrl, 40);
        }

        RenderRecipesForSelected();
    }

    private void RenderRecipesForSelected()
    {
        if (_state == null || string.IsNullOrWhiteSpace(_selectedComponentApi)) return;

        var baseByApi = _state.Catalog.BaseComponents.ToDictionary(b => b.ApiName, b => b, StringComparer.OrdinalIgnoreCase);
        var allComps = _state.GetAllComps();

        var matches = _state.Catalog.CompletedItems
            .Where(it => it.Composition.Count == 2 &&
                         (it.Composition[0].Equals(_selectedComponentApi, StringComparison.OrdinalIgnoreCase) ||
                          it.Composition[1].Equals(_selectedComponentApi, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(it => it.IsEmblem)
            .ThenBy(it => it.Name)
            .ToList();

        foreach (var item in matches)
        {
            var partnerApi = item.Composition[0].Equals(_selectedComponentApi, StringComparison.OrdinalIgnoreCase)
                ? item.Composition[1]
                : item.Composition[0];
            baseByApi.TryGetValue(partnerApi, out var partner);

            var card = new Border
            {
                Background = (Brush)FindResource("BgCardBrush"),
                BorderBrush = (Brush)FindResource("BorderBrushSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var stack = new StackPanel();

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var resultImg = new Image { Width = 30, Height = 30, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(resultImg, 0);
            top.Children.Add(resultImg);
            _ = LoadImageAsync(resultImg, item.LocalIconPath, item.IconUrl, 44);

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = item.Name,
                Foreground = item.IsEmblem ? (Brush)FindResource("AccentTealBrush") : (Brush)FindResource("TextPrimaryBrush"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5
            });
            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                textCol.Children.Add(new TextBlock
                {
                    Text = item.Description,
                    Foreground = (Brush)FindResource("TextMutedBrush"),
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 6, 0)
                });
            }
            Grid.SetColumn(textCol, 1);
            top.Children.Add(textCol);

            // Partner component badge
            var partnerBox = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Ghép với: {partner?.Name ?? partnerApi}"
            };
            partnerBox.Children.Add(new TextBlock
            {
                Text = "+",
                Foreground = (Brush)FindResource("AccentGoldBrush"),
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var partnerImg = new Image { Width = 22, Height = 22 };
            partnerBox.Children.Add(partnerImg);
            Grid.SetColumn(partnerBox, 2);
            top.Children.Add(partnerBox);
            if (partner != null)
            {
                _ = LoadImageAsync(partnerImg, partner.LocalIconPath, partner.IconUrl, 36);
            }

            stack.Children.Add(top);

            // Comps using this completed item
            var usedIn = allComps
                .Where(c => c.Units.Any(u => u.RecommendedItems.Contains(item.ApiName, StringComparer.OrdinalIgnoreCase)))
                .Take(4)
                .ToList();

            if (usedIn.Count > 0)
            {
                var compsWrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var comp in usedIn)
                {
                    var linkBtn = new Button
                    {
                        Content = $"[{comp.Tier}] {comp.Name}",
                        Style = (Style)FindResource("FlatButtonStyle"),
                        Padding = new Thickness(6, 2, 6, 2),
                        FontSize = 10,
                        Margin = new Thickness(0, 0, 4, 2)
                    };
                    linkBtn.Click += (_, _) => CompSelected?.Invoke(comp);
                    compsWrap.Children.Add(linkBtn);
                }
                stack.Children.Add(compsWrap);
            }

            card.Child = stack;
            RecipesPanel.Children.Add(card);
        }
    }

    private async Task LoadImageAsync(Image target, string? localPath, string? iconUrl, int decodeWidth)
    {
        var source = await BitmapCacheHelper.GetOrFetchAsync(localPath, iconUrl, _state?.IconCache, decodeWidth);
        if (source != null)
        {
            await target.Dispatcher.InvokeAsync(() => target.Source = source);
        }
    }

    private static string ShortLabel(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 2 ? name : string.Join(' ', parts.Take(2));
    }
}
