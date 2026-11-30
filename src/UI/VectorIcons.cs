using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace OmniUninstaller
{
    internal enum MacIconKind
    {
        None,
        AppLogo,
        AllApps,
        Desktop,
        HiddenSystem,
        StoreBag,
        PortableBox,
        PackageMgr,
        WarningOrphan,
        Search,
        ClearX,
        Refresh,
        Settings,
        JunkAll,
        JunkCache,
        JunkBrowser,
        JunkFolder,
        JunkStorage,
        Sweep,
        Check,
        Sun,
        Moon,
        SidebarToggle,
        Trash,
        Bolt,
        SparkClean,
        Folder,
        Registry,
        Copy,
        Shield,
        ChevronDown,
        ChevronRight,
        Overview,
        Whitelist,
        WinMinimize,
        WinMaximize,
        WinRestore,
        WinClose
    }

    internal static class VectorIcons
    {
        public static void Draw(Graphics g, MacIconKind kind, RectangleF bounds, Color color, float strokeWidth)
        {
            if (kind == MacIconKind.None || bounds.Width < 4 || bounds.Height < 4)
                return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;

            using (Pen pen = new Pen(color, strokeWidth))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case MacIconKind.AppLogo:
                    {
                        // Fluent dark-tech cyan badge with electronic trash bin glyph (rubbish T)
                        using (GraphicsPath rp = DesignTokens.CreateRoundedRect(bounds, w * 0.25f))
                        using (LinearGradientBrush bg = new LinearGradientBrush(
                            bounds,
                            Color.FromArgb(255, 0, 210, 255),
                            Color.FromArgb(255, 0, 128, 214),
                            135f))
                        {
                            g.FillPath(bg, rp);
                        }
                        float bsw = Math.Max(1.1f, w * 0.078f);
                        using (Pen wp = new Pen(Color.FromArgb(255, 6, 19, 27), bsw))
                        using (SolidBrush cyanDot = new SolidBrush(Color.FromArgb(255, 6, 19, 27)))
                        {
                            wp.StartCap = LineCap.Round;
                            wp.EndCap = LineCap.Round;
                            wp.LineJoin = LineJoin.Round;

                            float lidY = y + h * 0.31f;
                            g.DrawLines(wp, new PointF[]
                            {
                                new PointF(x + w * 0.39f, lidY),
                                new PointF(x + w * 0.42f, y + h * 0.21f),
                                new PointF(x + w * 0.58f, y + h * 0.21f),
                                new PointF(x + w * 0.61f, lidY)
                            });
                            g.DrawLine(wp, x + w * 0.22f, lidY, x + w * 0.78f, lidY);
                            g.DrawPolygon(wp, new PointF[]
                            {
                                new PointF(x + w * 0.28f, lidY + h * 0.06f),
                                new PointF(x + w * 0.72f, lidY + h * 0.06f),
                                new PointF(x + w * 0.66f, y + h * 0.79f),
                                new PointF(x + w * 0.34f, y + h * 0.79f)
                            });
                            g.DrawLine(wp, x + w * 0.50f, y + h * 0.46f, x + w * 0.50f, y + h * 0.68f);
                            g.DrawLine(wp, x + w * 0.39f, y + h * 0.46f, x + w * 0.41f, y + h * 0.68f);
                            g.DrawLine(wp, x + w * 0.61f, y + h * 0.46f, x + w * 0.59f, y + h * 0.68f);
                            float lr = Math.Max(0.9f, w * 0.036f);
                            g.FillEllipse(cyanDot, x + w * 0.74f - lr, lidY - h * 0.07f - lr, lr * 2f, lr * 2f);
                        }
                        break;
                    }
                    case MacIconKind.AllApps:
                    {
                        float cell = w * 0.36f;
                        float gap = w * 0.14f;
                        float ox = x + (w - (cell * 2 + gap)) / 2f;
                        float oy = y + (h - (cell * 2 + gap)) / 2f;
                        DrawRoundedBox(g, pen, ox, oy, cell, cell, 1.5f);
                        DrawRoundedBox(g, pen, ox + cell + gap, oy, cell, cell, 1.5f);
                        DrawRoundedBox(g, pen, ox, oy + cell + gap, cell, cell, 1.5f);
                        DrawRoundedBox(g, pen, ox + cell + gap, oy + cell + gap, cell, cell, 1.5f);
                        break;
                    }
                    case MacIconKind.Desktop:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.10f, y + h * 0.14f, w * 0.80f, h * 0.54f, 2f);
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.68f, x + w * 0.50f, y + h * 0.86f);
                        g.DrawLine(pen, x + w * 0.28f, y + h * 0.86f, x + w * 0.72f, y + h * 0.86f);
                        break;
                    }
                    case MacIconKind.HiddenSystem:
                    {
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.50f, y + h * 0.12f),
                            new PointF(x + w * 0.88f, y + h * 0.32f),
                            new PointF(x + w * 0.50f, y + h * 0.52f),
                            new PointF(x + w * 0.12f, y + h * 0.32f)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.12f, y + h * 0.54f),
                            new PointF(x + w * 0.50f, y + h * 0.74f),
                            new PointF(x + w * 0.88f, y + h * 0.54f)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.18f, y + h * 0.74f),
                            new PointF(x + w * 0.50f, y + h * 0.90f),
                            new PointF(x + w * 0.82f, y + h * 0.74f)
                        });
                        break;
                    }
                    case MacIconKind.StoreBag:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.16f, y + h * 0.32f, w * 0.68f, h * 0.56f, 2f);
                        g.DrawArc(pen, x + w * 0.32f, y + h * 0.12f, w * 0.36f, h * 0.40f, 180, 180);
                        break;
                    }
                    case MacIconKind.PortableBox:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.14f, y + h * 0.22f, w * 0.72f, h * 0.62f, 2f);
                        g.DrawLine(pen, x + w * 0.14f, y + h * 0.42f, x + w * 0.86f, y + h * 0.42f);
                        g.DrawLine(pen, x + w * 0.38f, y + h * 0.58f, x + w * 0.62f, y + h * 0.58f);
                        break;
                    }
                    case MacIconKind.PackageMgr:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.12f, y + h * 0.18f, w * 0.76f, h * 0.64f, 2.2f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.28f, y + h * 0.38f),
                            new PointF(x + w * 0.44f, y + h * 0.50f),
                            new PointF(x + w * 0.28f, y + h * 0.62f)
                        });
                        g.DrawLine(pen, x + w * 0.52f, y + h * 0.62f, x + w * 0.72f, y + h * 0.62f);
                        break;
                    }
                    case MacIconKind.WarningOrphan:
                    {
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.50f, y + h * 0.14f),
                            new PointF(x + w * 0.88f, y + h * 0.84f),
                            new PointF(x + w * 0.12f, y + h * 0.84f)
                        });
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.40f, x + w * 0.50f, y + h * 0.60f);
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.72f, x + w * 0.50f, y + h * 0.74f);
                        break;
                    }
                    case MacIconKind.Search:
                    {
                        float d = w * 0.64f;
                        g.DrawEllipse(pen, x + w * 0.10f, y + h * 0.10f, d, d);
                        g.DrawLine(pen, x + w * 0.64f, y + h * 0.64f, x + w * 0.90f, y + h * 0.90f);
                        break;
                    }
                    case MacIconKind.ClearX:
                    {
                        g.DrawLine(pen, x + w * 0.24f, y + h * 0.24f, x + w * 0.76f, y + h * 0.76f);
                        g.DrawLine(pen, x + w * 0.76f, y + h * 0.24f, x + w * 0.24f, y + h * 0.76f);
                        break;
                    }
                    case MacIconKind.Refresh:
                    {
                        RectangleF arcRect = new RectangleF(x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                        g.DrawArc(pen, arcRect, -40, 290);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.66f, y + h * 0.12f),
                            new PointF(x + w * 0.82f, y + h * 0.26f),
                            new PointF(x + w * 0.64f, y + h * 0.34f)
                        });
                        break;
                    }
                    case MacIconKind.Settings:
                    {
                        float cx = x + w * 0.50f;
                        float cy = y + h * 0.50f;
                        float rIn = w * 0.18f;
                        float rOut = w * 0.34f;
                        g.DrawEllipse(pen, cx - rIn, cy - rIn, rIn * 2f, rIn * 2f);
                        for (int i = 0; i < 6; i++)
                        {
                            double ang = i * Math.PI / 3.0;
                            float x1 = cx + (float)(Math.Cos(ang) * (rOut - 1.5f));
                            float y1 = cy + (float)(Math.Sin(ang) * (rOut - 1.5f));
                            float x2 = cx + (float)(Math.Cos(ang) * (rOut + 2.2f));
                            float y2 = cy + (float)(Math.Sin(ang) * (rOut + 2.2f));
                            g.DrawLine(pen, x1, y1, x2, y2);
                        }
                        g.DrawEllipse(pen, cx - rOut, cy - rOut, rOut * 2f, rOut * 2f);
                        break;
                    }
                    case MacIconKind.JunkAll:
                    {
                        // Electronic trash bin outline icon for sidebar/titlebar
                        g.DrawLine(pen, x + w * 0.16f, y + h * 0.28f, x + w * 0.84f, y + h * 0.28f);
                        g.DrawLine(pen, x + w * 0.36f, y + h * 0.14f, x + w * 0.64f, y + h * 0.14f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.24f, y + h * 0.28f),
                            new PointF(x + w * 0.29f, y + h * 0.86f),
                            new PointF(x + w * 0.71f, y + h * 0.86f),
                            new PointF(x + w * 0.76f, y + h * 0.28f)
                        });
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.42f, x + w * 0.50f, y + h * 0.66f);
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.72f, x + w * 0.50f, y + h * 0.74f);
                        break;
                    }
                    case MacIconKind.JunkCache:
                    {
                        // Chip / Cache lines icon
                        DrawRoundedBox(g, pen, x + w * 0.22f, y + h * 0.22f, w * 0.56f, h * 0.56f, 2f);
                        g.DrawLine(pen, x + w * 0.38f, y + h * 0.08f, x + w * 0.38f, y + h * 0.22f);
                        g.DrawLine(pen, x + w * 0.62f, y + h * 0.08f, x + w * 0.62f, y + h * 0.22f);
                        g.DrawLine(pen, x + w * 0.38f, y + h * 0.78f, x + w * 0.38f, y + h * 0.92f);
                        g.DrawLine(pen, x + w * 0.62f, y + h * 0.78f, x + w * 0.62f, y + h * 0.92f);
                        g.DrawLine(pen, x + w * 0.08f, y + h * 0.50f, x + w * 0.22f, y + h * 0.50f);
                        g.DrawLine(pen, x + w * 0.78f, y + h * 0.50f, x + w * 0.92f, y + h * 0.50f);
                        g.DrawRectangle(pen, x + w * 0.38f, y + h * 0.38f, w * 0.24f, h * 0.24f);
                        break;
                    }
                    case MacIconKind.JunkBrowser:
                    {
                        // Globe / App cache icon
                        g.DrawEllipse(pen, x + w * 0.12f, y + h * 0.12f, w * 0.76f, h * 0.76f);
                        g.DrawEllipse(pen, x + w * 0.32f, y + h * 0.12f, w * 0.36f, h * 0.76f);
                        g.DrawLine(pen, x + w * 0.14f, y + h * 0.50f, x + w * 0.86f, y + h * 0.50f);
                        break;
                    }
                    case MacIconKind.JunkFolder:
                    {
                        // Empty / useless folder icon with small inner cross
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.12f, y + h * 0.24f),
                            new PointF(x + w * 0.38f, y + h * 0.24f),
                            new PointF(x + w * 0.48f, y + h * 0.34f),
                            new PointF(x + w * 0.88f, y + h * 0.34f),
                            new PointF(x + w * 0.88f, y + h * 0.82f),
                            new PointF(x + w * 0.12f, y + h * 0.82f),
                            new PointF(x + w * 0.12f, y + h * 0.24f)
                        });
                        g.DrawLine(pen, x + w * 0.40f, y + h * 0.50f, x + w * 0.60f, y + h * 0.70f);
                        g.DrawLine(pen, x + w * 0.60f, y + h * 0.50f, x + w * 0.40f, y + h * 0.70f);
                        break;
                    }
                    case MacIconKind.JunkStorage:
                    {
                        // Disk storage wedge icon
                        DrawRoundedBox(g, pen, x + w * 0.12f, y + h * 0.20f, w * 0.76f, h * 0.60f, 2.2f);
                        g.DrawLine(pen, x + w * 0.12f, y + h * 0.60f, x + w * 0.88f, y + h * 0.60f);
                        g.DrawLine(pen, x + w * 0.26f, y + h * 0.70f, x + w * 0.42f, y + h * 0.70f);
                        g.DrawLine(pen, x + w * 0.70f, y + h * 0.70f, x + w * 0.74f, y + h * 0.70f);
                        break;
                    }
                    case MacIconKind.Sweep:
                    {
                        // Sparkle + sweep clean
                        g.DrawLine(pen, x + w * 0.50f, y + h * 0.10f, x + w * 0.50f, y + h * 0.50f);
                        g.DrawLine(pen, x + w * 0.30f, y + h * 0.50f, x + w * 0.70f, y + h * 0.50f);
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.30f, y + h * 0.50f),
                            new PointF(x + w * 0.70f, y + h * 0.50f),
                            new PointF(x + w * 0.82f, y + h * 0.86f),
                            new PointF(x + w * 0.18f, y + h * 0.86f)
                        });
                        g.DrawLine(pen, x + w * 0.42f, y + h * 0.64f, x + w * 0.38f, y + h * 0.86f);
                        g.DrawLine(pen, x + w * 0.58f, y + h * 0.64f, x + w * 0.62f, y + h * 0.86f);
                        break;
                    }
                    case MacIconKind.Check:
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.18f, y + h * 0.54f),
                            new PointF(x + w * 0.42f, y + h * 0.76f),
                            new PointF(x + w * 0.82f, y + h * 0.26f)
                        });
                        break;
                    }
                    case MacIconKind.Sun:
                    {
                        float cx = x + w * 0.50f;
                        float cy = y + h * 0.50f;
                        float r = w * 0.21f;
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            g.DrawLine(pen,
                                cx + (float)(Math.Cos(a) * w * 0.34f),
                                cy + (float)(Math.Sin(a) * w * 0.34f),
                                cx + (float)(Math.Cos(a) * w * 0.44f),
                                cy + (float)(Math.Sin(a) * w * 0.44f));
                        }
                        break;
                    }
                    case MacIconKind.Moon:
                    {
                        GraphicsPath mp = new GraphicsPath();
                        mp.AddArc(x + w * 0.16f, y + h * 0.14f, w * 0.70f, h * 0.70f, 55, 250);
                        g.DrawPath(pen, mp);
                        mp.Dispose();
                        g.DrawArc(pen, x + w * 0.36f, y + h * 0.16f, w * 0.48f, h * 0.54f, 110, 155);
                        break;
                    }
                    case MacIconKind.SidebarToggle:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.10f, y + h * 0.16f, w * 0.80f, h * 0.68f, 2f);
                        g.DrawLine(pen, x + w * 0.36f, y + h * 0.16f, x + w * 0.36f, y + h * 0.84f);
                        break;
                    }
                    case MacIconKind.Trash:
                    {
                        g.DrawLine(pen, x + w * 0.18f, y + h * 0.28f, x + w * 0.82f, y + h * 0.28f);
                        g.DrawLine(pen, x + w * 0.36f, y + h * 0.14f, x + w * 0.64f, y + h * 0.14f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.26f, y + h * 0.28f),
                            new PointF(x + w * 0.30f, y + h * 0.86f),
                            new PointF(x + w * 0.70f, y + h * 0.86f),
                            new PointF(x + w * 0.74f, y + h * 0.28f)
                        });
                        g.DrawLine(pen, x + w * 0.42f, y + h * 0.44f, x + w * 0.42f, y + h * 0.70f);
                        g.DrawLine(pen, x + w * 0.58f, y + h * 0.44f, x + w * 0.58f, y + h * 0.70f);
                        break;
                    }
                    case MacIconKind.Bolt:
                    {
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.56f, y + h * 0.10f),
                            new PointF(x + w * 0.22f, y + h * 0.54f),
                            new PointF(x + w * 0.48f, y + h * 0.54f),
                            new PointF(x + w * 0.42f, y + h * 0.90f),
                            new PointF(x + w * 0.78f, y + h * 0.44f),
                            new PointF(x + w * 0.52f, y + h * 0.44f)
                        });
                        break;
                    }
                    case MacIconKind.SparkClean:
                    {
                        g.DrawLine(pen, x + w * 0.76f, y + h * 0.14f, x + w * 0.38f, y + h * 0.52f);
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.26f, y + h * 0.48f),
                            new PointF(x + w * 0.52f, y + h * 0.74f),
                            new PointF(x + w * 0.26f, y + h * 0.88f),
                            new PointF(x + w * 0.12f, y + h * 0.74f)
                        });
                        break;
                    }
                    case MacIconKind.Folder:
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.12f, y + h * 0.24f),
                            new PointF(x + w * 0.38f, y + h * 0.24f),
                            new PointF(x + w * 0.48f, y + h * 0.34f),
                            new PointF(x + w * 0.88f, y + h * 0.34f),
                            new PointF(x + w * 0.88f, y + h * 0.82f),
                            new PointF(x + w * 0.12f, y + h * 0.82f),
                            new PointF(x + w * 0.12f, y + h * 0.24f)
                        });
                        break;
                    }
                    case MacIconKind.Registry:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.14f, y + h * 0.14f, w * 0.30f, h * 0.30f, 1.5f);
                        DrawRoundedBox(g, pen, x + w * 0.56f, y + h * 0.14f, w * 0.30f, h * 0.30f, 1.5f);
                        DrawRoundedBox(g, pen, x + w * 0.56f, y + h * 0.56f, w * 0.30f, h * 0.30f, 1.5f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.29f, y + h * 0.44f),
                            new PointF(x + w * 0.29f, y + h * 0.71f),
                            new PointF(x + w * 0.56f, y + h * 0.71f)
                        });
                        break;
                    }
                    case MacIconKind.Copy:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.34f, y + h * 0.32f, w * 0.50f, h * 0.54f, 1.8f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.26f, y + h * 0.68f),
                            new PointF(x + w * 0.16f, y + h * 0.68f),
                            new PointF(x + w * 0.16f, y + h * 0.16f),
                            new PointF(x + w * 0.64f, y + h * 0.16f),
                            new PointF(x + w * 0.64f, y + h * 0.26f)
                        });
                        break;
                    }
                    case MacIconKind.Shield:
                    {
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.50f, y + h * 0.12f),
                            new PointF(x + w * 0.84f, y + h * 0.26f),
                            new PointF(x + w * 0.76f, y + h * 0.66f),
                            new PointF(x + w * 0.50f, y + h * 0.88f),
                            new PointF(x + w * 0.24f, y + h * 0.66f),
                            new PointF(x + w * 0.16f, y + h * 0.26f)
                        });
                        break;
                    }
                    case MacIconKind.ChevronDown:
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.22f, y + h * 0.36f),
                            new PointF(x + w * 0.50f, y + h * 0.66f),
                            new PointF(x + w * 0.78f, y + h * 0.36f)
                        });
                        break;
                    }
                    case MacIconKind.ChevronRight:
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.36f, y + h * 0.22f),
                            new PointF(x + w * 0.66f, y + h * 0.50f),
                            new PointF(x + w * 0.36f, y + h * 0.78f)
                        });
                        break;
                    }
                    case MacIconKind.Overview:
                    {
                        DrawRoundedBox(g, pen, x + w * 0.12f, y + h * 0.12f, w * 0.34f, h * 0.44f, 1.8f);
                        DrawRoundedBox(g, pen, x + w * 0.54f, y + h * 0.12f, w * 0.34f, h * 0.28f, 1.8f);
                        DrawRoundedBox(g, pen, x + w * 0.12f, y + h * 0.64f, w * 0.34f, h * 0.24f, 1.8f);
                        DrawRoundedBox(g, pen, x + w * 0.54f, y + h * 0.48f, w * 0.34f, h * 0.40f, 1.8f);
                        break;
                    }
                    case MacIconKind.Whitelist:
                    {
                        g.DrawPolygon(pen, new PointF[]
                        {
                            new PointF(x + w * 0.50f, y + h * 0.10f),
                            new PointF(x + w * 0.84f, y + h * 0.24f),
                            new PointF(x + w * 0.78f, y + h * 0.64f),
                            new PointF(x + w * 0.50f, y + h * 0.90f),
                            new PointF(x + w * 0.22f, y + h * 0.64f),
                            new PointF(x + w * 0.16f, y + h * 0.24f)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.34f, y + h * 0.50f),
                            new PointF(x + w * 0.46f, y + h * 0.63f),
                            new PointF(x + w * 0.68f, y + h * 0.38f)
                        });
                        break;
                    }
                    case MacIconKind.WinMinimize:
                    {
                        g.DrawLine(pen, x + w * 0.20f, y + h * 0.52f, x + w * 0.80f, y + h * 0.52f);
                        break;
                    }
                    case MacIconKind.WinMaximize:
                    {
                        g.DrawRectangle(pen, x + w * 0.20f, y + h * 0.20f, w * 0.60f, h * 0.60f);
                        break;
                    }
                    case MacIconKind.WinRestore:
                    {
                        g.DrawRectangle(pen, x + w * 0.18f, y + h * 0.32f, w * 0.50f, h * 0.50f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.34f, y + h * 0.32f),
                            new PointF(x + w * 0.34f, y + h * 0.18f),
                            new PointF(x + w * 0.82f, y + h * 0.18f),
                            new PointF(x + w * 0.82f, y + h * 0.66f),
                            new PointF(x + w * 0.68f, y + h * 0.66f)
                        });
                        break;
                    }
                    case MacIconKind.WinClose:
                    {
                        g.DrawLine(pen, x + w * 0.22f, y + h * 0.22f, x + w * 0.78f, y + h * 0.78f);
                        g.DrawLine(pen, x + w * 0.78f, y + h * 0.22f, x + w * 0.22f, y + h * 0.78f);
                        break;
                    }
                }
            }
        }

        private static void DrawRoundedBox(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath p = DesignTokens.CreateRoundedRect(new RectangleF(x, y, w, h), r))
            {
                g.DrawPath(pen, p);
            }
        }
    }
}
