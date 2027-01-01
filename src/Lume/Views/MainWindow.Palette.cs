using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Lume.Controls;
using Lume.Lighting.Profiles;
using static Lume.Localization.Localizer;

namespace Lume.Views;

public partial class MainWindow
{
    private void PickColor(object sender, RoutedEventArgs e)
    {
        var picker = new ColorPicker(this.Draft.ToColor()) { Owner = this };

        if (picker.ShowDialog() == true)
        {
            this.SetColor(picker.SelectedColor);
        }
    }

    private void UpdatePalette(Action<List<int>> edit)
    {
        var palette = this.Draft.ActivePalette!;
        var colors = palette.Colors.ToList();

        edit(colors);

        this.Draft = this.Draft.WithPalette(palette with { Colors = colors.ToArray() });
        this.Refresh();
    }

    private int? ChooseColor(Color initial, string title, string confirm = "UseColor")
    {
        var picker = new ColorPicker(initial) { Owner = this, Title = title };
        picker.Accept.Content = T(confirm);

        if (picker.ShowDialog() != true)
        {
            return null;
        }

        var color = picker.SelectedColor;

        return color.R << 16 | color.G << 8 | color.B;
    }

    private void EditColor(int index)
    {
        var palette = this.Draft.ActivePalette!;
        string title = !palette.Paired ? T("EditColor")
            : T(index % 2 == 0 ? "PairBackground" : "PairFlash", index / 2 + 1);

        if (this.ChooseColor(LightingColors.FromRgb(palette.Colors[index]), title) is int color)
        {
            this.UpdatePalette(colors => colors[index] = color);
        }
    }

    private void AddEntry()
    {
        var palette = this.Draft.ActivePalette!;

        if (!palette.CanAdd)
        {
            return;
        }

        if (!palette.Paired)
        {
            if (this.ChooseColor(this.Draft.ToColor(), T("AddColor")) is int color)
            {
                this.UpdatePalette(colors => colors.Add(color));
            }

            return;
        }

        // Update the palette only after both colors are confirmed.
        if (this.ChooseColor(LightingColors.FromRgb(palette.Colors[^2]), T("NewBackground"), "Next") is int background &&
            this.ChooseColor(LightingColors.FromRgb(palette.Colors[^1]), T("NewFlash"), "AddPair") is int flash)
        {
            this.UpdatePalette(colors => colors.AddRange([background, flash]));
        }
    }

    private void ShowPalette(Palette palette)
    {
        this.PaletteEntries.Children.Clear();

        for (int i = 0; i < palette.Count; i++)
        {
            var tile = new StackPanel { Orientation = Orientation.Horizontal };

            for (int part = 0; part < palette.EntrySize; part++)
            {
                int index = i * palette.EntrySize + part;
                int rgb = palette.Colors[index];
                var color = LightingColors.FromRgb(rgb);
                string label = T(!palette.Paired ? "ColorNumber" : part == 0 ? "PairBackground" : "PairFlash", i + 1);

                double size = palette.Count <= 3 ? 28 : !palette.Paired ? 26 : palette.CanAdd ? 24 : 21;
                var sample = new Grid { Width = size, Height = size };

                sample.Children.Add(new Ellipse
                {
                    Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                    StrokeThickness = 1,
                    Fill = new SolidColorBrush(color)
                });

                if (part == 1)
                {
                    sample.Children.Add(new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse("M8,0 L1,8 H5 L3,15 L11,6 H7 Z"),
                        Fill = color.R * 299 + color.G * 587 + color.B * 114 > 140000 ? Brushes.Black : Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }

                var swatch = new Button
                {
                    Background = Brushes.Transparent,
                    Width = palette.Count <= 3 ? 36 : !palette.Paired ? 35 : palette.CanAdd ? 30 : 25,
                    Height = 40,
                    ToolTip = $"{label}  #{rgb:X6} · " + T(palette.Count == 1 ? "Edit" : palette.Paired ? "DragPair" : "DragColor"),
                    Content = sample
                };

                System.Windows.Automation.AutomationProperties.SetName(swatch, label);

                swatch.Click += (_, _) => this.EditColor(index);

                if (palette.Count > 1)
                {
                    this.EnableColorDrag(swatch, i, palette.Count);
                }

                tile.Children.Add(swatch);
            }

            tile.Children.Add(this.CreateColorOptions(i, palette));
            this.PaletteEntries.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(34, 38, 50)),
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(0, 0, 6, 0),
                Child = tile
            });
        }

        if (palette.CanAdd)
        {
            string label = T(palette.Paired ? "AddPair" : "AddColor");
            var add = new Button { Content = "+", Width = 40, Height = 40, FontSize = 21, ToolTip = label };

            System.Windows.Automation.AutomationProperties.SetName(add, label);

            add.Click += (_, _) => this.AddEntry();
            this.PaletteEntries.Children.Add(add);
        }
    }

    private void MoveColor(int source, int target)
    {
        this.Draft = this.Draft.WithPalette(this.Draft.ActivePalette!.Move(source, target));
        this.Refresh();
    }

    private void EnableColorDrag(Button swatch, int source, int count)
    {
        Point start = default;
        bool dragging = false;

        swatch.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(this.PaletteEntries);
        swatch.PreviewMouseMove += (_, e) =>
        {
            if (!swatch.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point position = e.GetPosition(this.PaletteEntries);

            if (!dragging &&
                Math.Abs(position.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(position.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            dragging = true;
            int target = this.ColorAt(position, count);
            swatch.Cursor = target < 0 ? Cursors.No : Cursors.SizeWE;

            if (target < 0 || target == source)
            {
                this.DropMarker.Visibility = Visibility.Collapsed;

                return;
            }

            var tile = (Border)this.PaletteEntries.Children[target];
            double left = tile.TranslatePoint(new Point(), this.PaletteEntries).X;
            double edge = target < source ? left - 3 : left + tile.ActualWidth + 3;
            this.DropMarker.RenderTransform = new TranslateTransform(edge - this.DropMarker.Width / 2, 0);
            this.DropMarker.Visibility = Visibility.Visible;
        };

        swatch.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            // Consume the release before Button can open the color picker.
            e.Handled = true;
            int target = this.ColorAt(e.GetPosition(this.PaletteEntries), count);

            swatch.ReleaseMouseCapture();

            if (target >= 0 && target != source)
            {
                this.MoveColor(source, target);
            }
        };

        swatch.PreviewKeyDown += (_, e) =>
        {
            if (dragging && e.Key == Key.Escape)
            {
                e.Handled = true;
                swatch.ReleaseMouseCapture();
            }
        };

        swatch.LostMouseCapture += (_, _) =>
        {
            dragging = false;
            swatch.ClearValue(CursorProperty);

            this.DropMarker.Visibility = Visibility.Collapsed;
        };
    }

    private int ColorAt(Point position, int count)
    {
        if (position.X < 0 || position.Y < 0 || position.Y > this.PaletteEntries.ActualHeight)
        {
            return -1;
        }

        for (int i = 0; i < count; i++)
        {
            var tile = (Border)this.PaletteEntries.Children[i];
            double right = tile.TranslatePoint(new Point(), this.PaletteEntries).X + tile.ActualWidth;

            if (position.X <= right + (i < count - 1 ? tile.Margin.Right / 2 : 0))
            {
                return i;
            }
        }

        return -1;
    }

    private Button CreateColorOptions(int index, Palette palette)
    {
        int first = index * palette.EntrySize;
        int rgb = palette.Colors[first];
        string description = T(palette.Paired ? "PairOptions" : "ColorOptions", index + 1);
        string title = T(palette.Paired ? "PairNumber" : "ColorNumber", index + 1) + $"   #{rgb:X6}";

        if (palette.Paired)
        {
            title += $" · #{palette.Colors[first + 1]:X6}";
        }

        var options = new Button
        {
            Style = (Style)this.FindResource("ColorOptions"),
            ToolTip = new ToolTip
            {
                Content = description,
                Background = new SolidColorBrush(Color.FromRgb(27, 31, 41)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(59, 66, 82))
            }
        };

        System.Windows.Automation.AutomationProperties.SetName(options, description);

        var menu = new ContextMenu
        {
            Style = (Style)this.FindResource("ColorMenu"),
            DataContext = new { Title = title, Swatch = new SolidColorBrush(LightingColors.FromRgb(rgb)) },
            PlacementTarget = options,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top
        };

        void AddAction(string title, string icon, Action action, bool remove = false)
        {
            var item = new MenuItem { Header = T(title), Icon = Geometry.Parse(icon), Tag = remove ? "Remove" : null };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        AddAction(palette.Paired ? "EditBackground" : "EditColor", "M2,14 L3,10 12,1 15,4 6,13 Z M10,3 L13,6", () => this.EditColor(first));

        if (palette.Paired)
        {
            AddAction("EditFlash", "M10,1 L3,9 H7 L6,15 L13,7 H9 Z", () => this.EditColor(first + 1));
        }

        if (palette.CanAdd)
        {
            AddAction(palette.Paired ? "AddPair" : "AddColor", "M8,2 V14 M2,8 H14", this.AddEntry);
        }

        if (index > 0)
        {
            AddAction("MoveLeft", "M14,8 H2 M8,2 L2,8 8,14", () => this.MoveColor(index, index - 1));
        }

        if (index < palette.Count - 1)
        {
            AddAction("MoveRight", "M2,8 H14 M8,2 L14,8 8,14", () => this.MoveColor(index, index + 1));
        }

        if (palette.Count > 1)
        {
            AddAction(palette.Paired ? "RemovePair" : "RemoveColor",
                "M2,4 H14 M6,4 V2 H10 V4 M4,4 L5,15 H11 L12,4 M7,7 V12 M9,7 V12",
                () => this.UpdatePalette(list => list.RemoveRange(first, palette.EntrySize)), remove: true);
        }

        options.ContextMenu = menu;
        options.Click += (_, _) => menu.IsOpen = true;

        return options;
    }

    private void SetColor(Color color)
    {
        this.Draft = this.Draft with { R = color.R, G = color.G, B = color.B };
        this.Refresh();
    }
}
