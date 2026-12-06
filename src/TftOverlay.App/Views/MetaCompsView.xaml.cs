using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TftOverlay.App.Helpers;
using TftOverlay.App.ViewModels;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.App.Views;

public partial class MetaCompsView : UserControl
{
    private OverlayAppState? _state;
    private readonly CompFilterCriteria _criteria = new();
    private MetaComp? _selectedComp;
    private bool _suppressFilterEvents;
    private bool _componentChipsBuilt;
    private bool _champChipsBuilt;

    public event Action<string>? ToastRequested;
    public event Action? SyncPatchRequested;

    public MetaCompsView()
    {
        InitializeComponent();
    }

    public void BindState(OverlayAppState state)
    {
        _state = state;
        _componentChipsBuilt = false;
        _champChipsBuilt = false;
        RefreshCompsList();
    }

    public void OpenCompDetail(MetaComp comp)
    {
        _selectedComp = comp;
        RenderDetail(comp);
        ListPanel.Visibility = Visibility.Collapsed;
        DetailPanel.Visibility = Visibility.Visible;
    }

    public void ShowList()
    {
        DetailPanel.Visibility = Visibility.Collapsed;
        ListPanel.Visibility = Visibility.Visible;
    }

    public void RefreshData()
    {
        _componentChipsBuilt = false;
        _champChipsBuilt = false;
        ComponentChipsPanel.Children.Clear();
        ChampChipsPanel.Children.Clear();
        if (ItemFilterToggle.IsChecked == true) EnsureComponentChipsBuilt();
        if (ChampFilterToggle.IsChecked == true) EnsureChampChipsBuilt();
        RefreshCompsList();
        if (_selectedComp != null)
        {
            var refreshed = _state?.GetAllComps()
                .FirstOrDefault(c => c.Id.Equals(_selectedComp.Id, StringComparison.OrdinalIgnoreCase));
            if (refreshed != null)
            {
                _selectedComp = refreshed;
                RenderDetail(refreshed);
            }
            else
            {
                ShowList();
            }
        }
    }

    private void EnsureComponentChipsBuilt()
    {
        if (_componentChipsBuilt) return;
        ComponentChipsPanel.Children.Clear();
        if (_state == null || _state.Catalog.SetNumber <= 0) return;

        foreach (var compItem in _state.Catalog.BaseComponents)
        {
            var tb = new ToggleButton
            {
                Style = (Style)FindResource("FilterToggleStyle"),
                Tag = compItem.ApiName,
                ToolTip = compItem.Name,
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(4, 3, 5, 3)
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var img = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 4, 0) };
            row.Children.Add(img);
            row.Children.Add(new TextBlock
            {
                Text = ShortItemName(compItem.Name),
                Foreground = Brushes.WhiteSmoke,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            tb.Content = row;
            tb.IsChecked = _criteria.SelectedComponentApis.Contains(compItem.ApiName, StringComparer.OrdinalIgnoreCase);

            tb.Checked += (_, _) =>
            {
                _criteria.SelectedComponentApis.Add(compItem.ApiName);
                RefreshCompsList();
            };
            tb.Unchecked += (_, _) =>
            {
                _criteria.SelectedComponentApis.RemoveAll(x => x.Equals(compItem.ApiName, StringComparison.OrdinalIgnoreCase));
                RefreshCompsList();
            };

            ComponentChipsPanel.Children.Add(tb);
            _ = LoadImageAsync(img, compItem.LocalIconPath, compItem.IconUrl, 32);
        }

        _componentChipsBuilt = true;
    }

    private void EnsureChampChipsBuilt()
    {
        if (_champChipsBuilt) return;
        ChampChipsPanel.Children.Clear();
        if (_state == null || _state.Catalog.SetNumber <= 0) return;

        foreach (var champ in _state.Catalog.Champions.OrderBy(c => c.Cost).ThenBy(c => c.Name))
        {
            var tb = new ToggleButton
            {
                Style = (Style)FindResource("FilterToggleStyle"),
                Tag = champ.ApiName,
                ToolTip = $"{champ.Name} ({champ.Cost} vàng)",
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(4, 2, 6, 2),
                BorderBrush = GetCostBrush(champ.Cost)
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var img = new Image { Width = 18, Height = 18, Margin = new Thickness(0, 0, 4, 0) };
            row.Children.Add(img);
            row.Children.Add(new TextBlock
            {
                Text = champ.Name,
                Foreground = Brushes.WhiteSmoke,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            tb.Content = row;
            tb.IsChecked = _criteria.SelectedChampionApis.Contains(champ.ApiName);

            tb.Checked += (_, _) =>
            {
                _criteria.SelectedChampionApis.Add(champ.ApiName);
                RefreshCompsList();
            };
            tb.Unchecked += (_, _) =>
            {
                _criteria.SelectedChampionApis.Remove(champ.ApiName);
                RefreshCompsList();
            };

            ChampChipsPanel.Children.Add(tb);
            _ = LoadImageAsync(img, champ.LocalIconPath, champ.IconUrl, 36);
        }

        _champChipsBuilt = true;
    }

    private void RefreshCompsList()
    {
        CompsListPanel.Children.Clear();

        if (_state == null || _state.Catalog.SetNumber <= 0)
        {
            SourceSummaryText.Text = "Chưa có dữ liệu Set TFT.";
            EmptyTitleText.Text = "Chưa đồng bộ dữ liệu mùa TFT";
            EmptySubtitleText.Text = "Bấm nút bên dưới để tải miễn phí danh sách tướng, trang bị và đội hình khởi tạo từ CommunityDragon.";
            EmptySyncBtn.Visibility = Visibility.Visible;
            EmptyStatePanel.Visibility = Visibility.Visible;
            return;
        }

        var hasActiveFilters = !string.IsNullOrWhiteSpace(_criteria.SearchText)
            || _criteria.SelectedChampionApis.Count > 0
            || _criteria.SelectedComponentApis.Count > 0
            || !_criteria.Playstyle.Equals("Tất cả", StringComparison.OrdinalIgnoreCase);
        ResetFiltersBtn.Visibility = hasActiveFilters ? Visibility.Visible : Visibility.Collapsed;

        var allComps = _state.GetAllComps();
        var filtered = CompFilterService.FilterAndSort(allComps, _state.Catalog, _criteria);

        SourceSummaryText.Text = $"Set {_state.Catalog.SetNumber} • Patch {_state.Catalog.PatchVersion} • {_state.Snapshot.Source} • {filtered.Count}/{allComps.Count} bài";

        if (filtered.Count == 0)
        {
            EmptyTitleText.Text = "Không tìm thấy đội hình phù hợp";
            EmptySubtitleText.Text = "Thử xóa bớt bộ lọc tướng / mảnh đồ hoặc đổi từ khóa tìm kiếm.";
            EmptySyncBtn.Visibility = Visibility.Collapsed;
            EmptyStatePanel.Visibility = Visibility.Visible;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Collapsed;
        var champByApi = _state.Catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);

        foreach (var comp in filtered)
        {
            CompsListPanel.Children.Add(BuildCompCard(comp, champByApi));
        }
    }

    private Border BuildCompCard(MetaComp comp, Dictionary<string, ChampionInfo> champByApi)
    {
        var card = new Border
        {
            Background = (Brush)FindResource("BgCardBrush"),
            BorderBrush = comp.IsPinned ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("BorderBrushSubtle"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 7),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        card.MouseEnter += (_, _) => card.Background = (Brush)FindResource("BgCardHoverBrush");
        card.MouseLeave += (_, _) => card.Background = (Brush)FindResource("BgCardBrush");
        card.MouseLeftButtonUp += (_, _) => OpenCompDetail(comp);

        var root = new StackPanel();

        // Top row: Tier badge + Name + Pin + Copy Code
        var topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tierBadge = new Border
        {
            Background = GetTierBrush(comp.Tier),
            CornerRadius = new CornerRadius(4),
            Width = 22,
            Height = 20,
            Margin = new Thickness(0, 0, 7, 0),
            Child = new TextBlock
            {
                Text = comp.Tier,
                Foreground = ColorFromHex("#0E131B"),
                FontWeight = FontWeights.Bold,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(tierBadge, 0);
        topGrid.Children.Add(tierBadge);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(new TextBlock
        {
            Text = comp.Name,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 215
        });

        if (comp.IsCustom)
        {
            nameRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(25, 65, 65)),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(6, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = "Bài tủ",
                    Foreground = (Brush)FindResource("AccentTealBrush"),
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold
                }
            });
        }
        titleStack.Children.Add(nameRow);

        var statsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        statsRow.Children.Add(new TextBlock
        {
            Text = comp.Playstyle,
            Foreground = (Brush)FindResource("AccentTealBrush"),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 8, 0)
        });
        statsRow.Children.Add(new TextBlock
        {
            Text = $"Avg {comp.AvgPlacement:0.00}",
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            FontSize = 10.5,
            Margin = new Thickness(0, 0, 8, 0)
        });
        statsRow.Children.Add(new TextBlock
        {
            Text = $"Top4 {comp.Top4Rate:0.#}%",
            Foreground = (Brush)FindResource("SuccessGreenBrush"),
            FontSize = 10.5,
            Margin = new Thickness(0, 0, 8, 0)
        });
        statsRow.Children.Add(new TextBlock
        {
            Text = $"Win {comp.WinRate:0.#}%",
            Foreground = (Brush)FindResource("AccentGoldBrush"),
            FontSize = 10.5
        });
        titleStack.Children.Add(statsRow);

        Grid.SetColumn(titleStack, 1);
        topGrid.Children.Add(titleStack);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var pinBtn = new Button
        {
            Content = comp.IsPinned ? "★" : "☆",
            Style = (Style)FindResource("IconButtonStyle"),
            Foreground = comp.IsPinned ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("TextMutedBrush"),
            FontSize = 14,
            ToolTip = comp.IsPinned ? "Bỏ ghim" : "Ghim lên đầu"
        };
        pinBtn.Click += async (_, e) =>
        {
            e.Handled = true;
            if (_state != null)
            {
                await _state.TogglePinAsync(comp);
                RefreshCompsList();
            }
        };

        var copyBtn = new Button
        {
            Content = "Copy",
            Style = (Style)FindResource("FlatButtonStyle"),
            Padding = new Thickness(7, 3, 7, 3),
            FontSize = 10.5,
            Margin = new Thickness(3, 0, 0, 0),
            ToolTip = "Copy mã Team Planner để dán vào game"
        };
        copyBtn.Click += (_, e) =>
        {
            e.Handled = true;
            CopyTeamCode(comp);
        };

        actions.Children.Add(pinBtn);
        actions.Children.Add(copyBtn);
        Grid.SetColumn(actions, 2);
        topGrid.Children.Add(actions);

        root.Children.Add(topGrid);

        // Champion icon strip
        var champsStrip = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        var orderedUnits = comp.Units
            .OrderByDescending(u => u.IsCarry)
            .ThenByDescending(u => u.TargetStars)
            .ThenBy(u => champByApi.TryGetValue(u.ChampionApiName, out var ch) ? ch.Cost : 1)
            .ToList();

        foreach (var unit in orderedUnits)
        {
            champByApi.TryGetValue(unit.ChampionApiName, out var champ);
            var cost = champ?.Cost ?? 2;

            var slot = new Grid { Margin = new Thickness(0, 0, 5, 3), ToolTip = champ?.Name ?? unit.ChampionApiName };
            var frame = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(4),
                BorderBrush = GetCostBrush(cost),
                BorderThickness = new Thickness(unit.IsCarry ? 2 : 1.3),
                Background = new SolidColorBrush(Color.FromRgb(12, 18, 28))
            };
            var img = new Image { Stretch = Stretch.UniformToFill };
            frame.Child = img;
            slot.Children.Add(frame);

            if (unit.TargetStars >= 3)
            {
                slot.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(15, 12, 4)),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(2, 0, 2, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -4, 0, 0),
                    Child = new TextBlock
                    {
                        Text = "★★★",
                        FontSize = 6.5,
                        Foreground = (Brush)FindResource("AccentGoldBrush"),
                        FontWeight = FontWeights.Bold
                    }
                });
            }

            if (unit.IsCarry)
            {
                slot.Children.Add(new Border
                {
                    Background = (Brush)FindResource("AccentGoldBrush"),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(2, 0, 2, 0),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new TextBlock
                    {
                        Text = "C",
                        FontSize = 7,
                        Foreground = ColorFromHex("#0E131B"),
                        FontWeight = FontWeights.Bold
                    }
                });
            }

            champsStrip.Children.Add(slot);
            if (champ != null)
            {
                _ = LoadImageAsync(img, champ.LocalIconPath, champ.IconUrl, 40);
            }
        }

        root.Children.Add(champsStrip);
        card.Child = root;
        return card;
    }

    private void RenderDetail(MetaComp comp)
    {
        if (_state == null) return;

        DetailTierBadge.Background = GetTierBrush(comp.Tier);
        DetailTierText.Text = comp.Tier;
        DetailNameText.Text = comp.Name;
        DetailPinBtn.Content = comp.IsPinned ? "★" : "☆";
        DetailPinBtn.Foreground = comp.IsPinned ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("TextMutedBrush");

        DetailPlaystyleText.Text = comp.Playstyle;
        DetailAvgText.Text = $"Avg: {comp.AvgPlacement:0.00}";
        DetailTop4Text.Text = $"Top 4: {comp.Top4Rate:0.#}%";
        DetailWinText.Text = $"Win: {comp.WinRate:0.#}%";

        DetailTraitsPanel.Children.Clear();
        foreach (var tr in comp.ActiveTraits)
        {
            var active = tr.ActiveMinUnits > 0;
            DetailTraitsPanel.Children.Add(new Border
            {
                Background = active ? new SolidColorBrush(Color.FromRgb(32, 44, 64)) : new SolidColorBrush(Color.FromRgb(18, 25, 36)),
                BorderBrush = active ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("BorderBrushSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 5, 4),
                Child = new TextBlock
                {
                    Text = $"{tr.Count} {tr.TraitName}",
                    Foreground = active ? (Brush)FindResource("TextPrimaryBrush") : (Brush)FindResource("TextMutedBrush"),
                    FontSize = 11
                }
            });
        }

        DetailHexBoard.RenderBoard(comp.Units, _state.Catalog, _state.IconCache);

        // BIS Item Breakdown
        DetailItemsPanel.Children.Clear();
        var champByApi = _state.Catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var itemByApi = _state.Catalog.CompletedItems.ToDictionary(i => i.ApiName, i => i, StringComparer.OrdinalIgnoreCase);
        var baseByApi = _state.Catalog.BaseComponents.ToDictionary(b => b.ApiName, b => b, StringComparer.OrdinalIgnoreCase);

        var itemHolders = comp.Units
            .Where(u => u.RecommendedItems.Count > 0)
            .OrderByDescending(u => u.IsCarry)
            .ThenByDescending(u => u.IsTank)
            .ToList();

        if (itemHolders.Count == 0)
        {
            DetailItemsPanel.Children.Add(new TextBlock
            {
                Text = "Chưa gắn trang bị gợi ý cho đội hình này.",
                Foreground = (Brush)FindResource("TextMutedBrush"),
                FontSize = 11.5
            });
        }
        else
        {
            foreach (var holder in itemHolders)
            {
                champByApi.TryGetValue(holder.ChampionApiName, out var champ);
                var holderRow = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                var roleLabel = holder.IsCarry ? "Chủ lực" : (holder.IsTank ? "Chống chịu" : "Phụ trợ");
                holderRow.Children.Add(new TextBlock
                {
                    Text = $"{champ?.Name ?? holder.ChampionApiName} ({roleLabel}):",
                    Foreground = holder.IsCarry ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("TextPrimaryBrush"),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 0, 4)
                });

                foreach (var itemApi in holder.RecommendedItems)
                {
                    itemByApi.TryGetValue(itemApi, out var itemInfo);
                    var recipe = itemInfo?.Composition
                        .Select(cApi => baseByApi.TryGetValue(cApi, out var b) ? b.Name : cApi)
                        .ToList() ?? [];

                    var itemLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 3) };
                    var img = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0) };
                    itemLine.Children.Add(img);
                    itemLine.Children.Add(new TextBlock
                    {
                        Text = itemInfo != null
                            ? $"{itemInfo.Name}" + (recipe.Count == 2 ? $"  ({recipe[0]} + {recipe[1]})" : "")
                            : itemApi,
                        Foreground = (Brush)FindResource("TextPrimaryBrush"),
                        FontSize = 11.5,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    holderRow.Children.Add(itemLine);

                    if (itemInfo != null)
                    {
                        _ = LoadImageAsync(img, itemInfo.LocalIconPath, itemInfo.IconUrl, 36);
                    }
                }

                DetailItemsPanel.Children.Add(holderRow);
            }
        }

        DetailLevelingText.Text = string.IsNullOrWhiteSpace(comp.LevelingGuide)
            ? "2-1 lên 4, 3-2 lên 6, 4-2 lên 8 hoàn thiện khung."
            : comp.LevelingGuide;
        DetailNotesText.Text = comp.Notes;
        DetailCustomActionsPanel.Visibility = comp.IsCustom ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CopyTeamCode(MetaComp comp)
    {
        if (_state == null) return;
        var code = string.IsNullOrWhiteSpace(comp.TeamPlannerCode)
            ? TeamPlannerCodeService.Encode(comp.Units, _state.Catalog)
            : comp.TeamPlannerCode;

        if (string.IsNullOrWhiteSpace(code))
        {
            ToastRequested?.Invoke($"Set {_state.Catalog.SetNumber} chưa có mã Team Planner từ Riot.");
            return;
        }

        Clipboard.SetText(code);
        ToastRequested?.Invoke($"Đã copy mã Team Planner: {comp.Name}");
    }

    private async Task LoadImageAsync(Image target, string? localPath, string? iconUrl, int decodeWidth)
    {
        var source = await BitmapCacheHelper.GetOrFetchAsync(localPath, iconUrl, _state?.IconCache, decodeWidth);
        if (source != null)
        {
            await target.Dispatcher.InvokeAsync(() => target.Source = source);
        }
    }

    private static string ShortItemName(string full)
    {
        return full.Length <= 14 ? full : full[..13] + "…";
    }

    private static SolidColorBrush ColorFromHex(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private Brush GetTierBrush(string tier) => tier switch
    {
        "S" => (Brush)FindResource("TierSBrush"),
        "A" => (Brush)FindResource("TierABrush"),
        "B" => (Brush)FindResource("TierBBrush"),
        _ => (Brush)FindResource("TierCBrush")
    };

    private Brush GetCostBrush(int cost) => cost switch
    {
        1 => (Brush)FindResource("Cost1Brush"),
        2 => (Brush)FindResource("Cost2Brush"),
        3 => (Brush)FindResource("Cost3Brush"),
        4 => (Brush)FindResource("Cost4Brush"),
        _ => (Brush)FindResource("Cost5Brush")
    };

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ClearSearchBtn.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Collapsed : Visibility.Visible;
        _criteria.SearchText = SearchBox.Text;
        RefreshCompsList();
    }

    private void ClearSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
    }

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressFilterEvents) return;
        if (SortCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<CompSortMode>(tag, out var mode))
        {
            _criteria.SortMode = mode;
            RefreshCompsList();
        }
    }

    private void PlaystylePill_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressFilterEvents) return;
        if (sender is RadioButton rb && rb.Content is string style)
        {
            _criteria.Playstyle = style;
            RefreshCompsList();
        }
    }

    private void FilterToggle_Changed(object sender, RoutedEventArgs e)
    {
        var showItems = ItemFilterToggle.IsChecked == true;
        var showChamps = ChampFilterToggle.IsChecked == true;

        if (showItems) EnsureComponentChipsBuilt();
        if (showChamps) EnsureChampChipsBuilt();

        ItemFilterPanel.Visibility = showItems ? Visibility.Visible : Visibility.Collapsed;
        ChampFilterPanel.Visibility = showChamps ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ResetFiltersBtn_Click(object sender, RoutedEventArgs e)
    {
        _suppressFilterEvents = true;
        SearchBox.Text = string.Empty;
        _criteria.SearchText = string.Empty;
        _criteria.Playstyle = "Tất cả";
        PillAll.IsChecked = true;
        _criteria.SelectedChampionApis.Clear();
        _criteria.SelectedComponentApis.Clear();
        _suppressFilterEvents = false;

        _componentChipsBuilt = false;
        _champChipsBuilt = false;
        if (ItemFilterToggle.IsChecked == true) EnsureComponentChipsBuilt();
        if (ChampFilterToggle.IsChecked == true) EnsureChampChipsBuilt();
        RefreshCompsList();
    }

    private async void AddCustomCompBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _state.Catalog.SetNumber <= 0)
        {
            ToastRequested?.Invoke("Hãy đồng bộ dữ liệu Patch trước khi tạo bài tủ.");
            return;
        }

        var dlg = new CompEditorWindow(_state.Catalog, _state.IconCache, null)
        {
            Owner = Window.GetWindow(this)
        };
        if (dlg.ShowDialog() == true && dlg.ResultComp != null)
        {
            await _state.SaveCustomCompAsync(dlg.ResultComp);
            RefreshCompsList();
            ToastRequested?.Invoke($"Đã lưu bài tủ: {dlg.ResultComp.Name}");
        }
    }

    private async void EditCustomCompBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _selectedComp == null) return;

        var dlg = new CompEditorWindow(_state.Catalog, _state.IconCache, _selectedComp)
        {
            Owner = Window.GetWindow(this)
        };
        if (dlg.ShowDialog() == true && dlg.ResultComp != null)
        {
            await _state.SaveCustomCompAsync(dlg.ResultComp);
            _selectedComp = dlg.ResultComp;
            RenderDetail(_selectedComp);
            RefreshCompsList();
            ToastRequested?.Invoke($"Đã cập nhật bài tủ: {_selectedComp.Name}");
        }
    }

    private async void DeleteCustomCompBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _selectedComp == null) return;
        await _state.DeleteCustomCompAsync(_selectedComp.Id);
        _selectedComp = null;
        ShowList();
        RefreshCompsList();
        ToastRequested?.Invoke("Đã xóa bài tủ.");
    }

    private void BackToListBtn_Click(object sender, RoutedEventArgs e)
    {
        ShowList();
    }

    private async void DetailPinBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_state == null || _selectedComp == null) return;
        await _state.TogglePinAsync(_selectedComp);
        DetailPinBtn.Content = _selectedComp.IsPinned ? "★" : "☆";
        DetailPinBtn.Foreground = _selectedComp.IsPinned ? (Brush)FindResource("AccentGoldBrush") : (Brush)FindResource("TextMutedBrush");
        RefreshCompsList();
    }

    private void DetailCopyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedComp != null) CopyTeamCode(_selectedComp);
    }

    private void EmptySyncBtn_Click(object sender, RoutedEventArgs e)
    {
        SyncPatchRequested?.Invoke();
    }
}
