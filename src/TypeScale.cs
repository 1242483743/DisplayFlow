using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace DisplayFlow
{
    internal enum TextRole { Status, Caption, Body, Label, Section, Product, DialogTitle, PageTitle, Reading }

    internal static class TypeScale
    {
        private sealed class Role
        {
            public readonly double Size, LineHeight;
            public readonly FontWeight Weight;

            public Role(double size, double lineHeight, FontWeight weight)
            {
                Size = size;
                LineHeight = lineHeight;
                Weight = weight;
            }
        }

        private static readonly Role[] Roles = {
            new Role(11, 17, FontWeights.Normal),  // Status
            new Role(12, 19, FontWeights.Normal),  // Caption
            new Role(13, 21, FontWeights.Normal),  // Body
            new Role(13, 21, FontWeights.Medium),  // Label
            new Role(14, 22, FontWeights.Medium),  // Section
            new Role(15, 23, FontWeights.Medium),  // Product
            new Role(19, 28, FontWeights.Medium),  // Dialog title
            new Role(26, 36, FontWeights.Medium),  // Page title
            new Role(19, 27, FontWeights.Medium)   // Reading
        };

        private static readonly XmlLanguage Language = XmlLanguage.GetLanguage("zh-CN");
        private static readonly FontFamily Family = BuildFamily();
        private static readonly double[] DigitWidths = new double[Roles.Length];

        private static FontFamily BuildFamily()
        {
            var family = new FontFamily();
            family.FamilyNames.Add(XmlLanguage.GetLanguage("en-US"), "DisplayFlow UI");
            Map(family, "0000-052F, 1D00-1FFF, 2000-20CF, 2100-22FF, 2C60-2C7F, A720-A7FF, FB00-FB06",
                "Segoe UI, Segoe UI Symbol, Arial");
            Map(family, "2E80-303F, 31C0-31EF, 3400-4DBF, 4E00-9FFF, F900-FAFF, FE10-FE1F, FE30-FE4F, FF00-FFEF, 20000-2FA1F, 30000-323AF",
                "Microsoft YaHei UI, Microsoft YaHei, Microsoft JhengHei UI, SimSun, SimSun-ExtB, SimSun-ExtG");
            Map(family, "3040-30FF, 3190-319F, 31F0-31FF, 1B000-1B16F", "Yu Gothic UI, Meiryo UI, Microsoft YaHei UI");
            Map(family, "1100-11FF, 3130-318F, A960-A97F, AC00-D7FF", "Malgun Gothic, Microsoft YaHei UI");
            Map(family, "0590-08FF, FB1D-FDFF, FE70-FEFF", "Segoe UI, Tahoma, Arabic Typesetting");
            Map(family, "0900-0DFF, 11000-11FFF", "Nirmala UI, Segoe UI");
            Map(family, "0E00-0EFF", "Leelawadee UI, Segoe UI");
            Map(family, "1F000-1FAFF", "Segoe UI Emoji, Segoe UI Symbol");
            Map(family, "0000-10FFFF", "Segoe UI, Segoe UI Symbol, Global User Interface");
            return family;
        }

        private static void Map(FontFamily family, string coverage, string target)
        {
            family.FamilyMaps.Add(new FontFamilyMap { Unicode = coverage, Target = target });
        }

        private static void AlignGlyphs(FrameworkElement item)
        {
            item.Language = Language;
            // Native glyph advances preserve spacing and joining across scripts.
            Typography.SetKerning(item, true);
            TextOptions.SetTextFormattingMode(item, TextFormattingMode.Ideal);
        }

        public static void Apply(TextBlock item, TextRole role)
        {
            var style = Roles[(int)role];
            item.FontFamily = Family;
            item.FontSize = style.Size;
            item.FontWeight = style.Weight;
            item.LineHeight = style.LineHeight;
            item.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            AlignGlyphs(item);
        }

        public static void Apply(Control item, TextRole role = TextRole.Body)
        {
            var style = Roles[(int)role];
            item.FontFamily = Family;
            item.FontSize = style.Size;
            item.FontWeight = style.Weight;
            AlignGlyphs(item);
        }

        public static void Tabular(DependencyObject item)
        {
            Typography.SetNumeralAlignment(item, FontNumeralAlignment.Tabular);
            Typography.SetNumeralStyle(item, FontNumeralStyle.Lining);
            Typography.SetKerning(item, false);
        }

        public static double DigitWidth(TextRole role)
        {
            int index = (int)role;
            if (DigitWidths[index] != 0) return DigitWidths[index];
            var glyph = new TextBlock();
            Apply(glyph, role);
            Tabular(glyph);
            for (char digit = '0'; digit <= '9'; digit++)
            {
                glyph.Text = digit.ToString();
                glyph.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
                DigitWidths[index] = Math.Max(DigitWidths[index], glyph.DesiredSize.Width);
            }
            return DigitWidths[index];
        }
    }

    internal sealed class TabularReading : StackPanel
    {
        private readonly TextRole role;
        private string text;

        public TabularReading(string text, TextRole role = TextRole.Body)
        {
            this.role = role;
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            SetValue(text);
        }

        public void SetValue(string value)
        {
            if (text == value) return;
            text = value;
            Ui.Name(this, value);
            Children.Clear();
            foreach (char character in value)
            {
                var glyph = Ui.Text(character.ToString(), role);
                glyph.TextTrimming = TextTrimming.None;
                if (character >= '0' && character <= '9')
                {
                    TypeScale.Tabular(glyph);
                    glyph.Width = TypeScale.DigitWidth(role);
                    glyph.TextAlignment = TextAlignment.Center;
                }
                Children.Add(glyph);
            }
        }
    }
}
