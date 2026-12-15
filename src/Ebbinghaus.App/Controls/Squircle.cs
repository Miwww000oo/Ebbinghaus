using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 连续曲率圆角：角由超椭圆（|x|^n + |y|^n = F^n）描出来，曲率从直边的 0 连续长到角尖再落回 0，
/// 没有圆弧与直边相接时的那一下突变。
///
/// n = 2.8、角占位 F = 1.5 × 标称半径，是按「回旋曲线 + 圆弧 + 回旋曲线」的连续圆角拟合出来的
/// （最大偏差不到半径的 0.5%）。着色器的机身、XAML 的描边与各装饰层都从这里取轮廓，
/// 三者严丝合缝，折射带才会贴着边走。
/// </summary>
internal static class Squircle
{
    /// <summary>超椭圆指数。2 是圆，越大角越方。</summary>
    public const double Exponent = 2.8;

    /// <summary>角占位相对标称半径的倍数。</summary>
    public const double FootprintScale = 1.5;

    private const int Segments = 24;

    /// <summary>机身边缘的角占位：标称半径的 1.5 倍，但不越过机身盒子的半边（越过就成了胶囊）。</summary>
    public static double Footprint(double radius, double half)
        => Math.Min(FootprintScale * Math.Max(0, radius), Math.Max(0, half));

    /// <summary>
    /// 超椭圆圆角矩形的轮廓点。inset 是盒子相对元素自身的内缩，footprint 是角的占位，
    /// band &gt; 0 时只保留贴着上边的这一条带（顶部高光用）。
    /// </summary>
    public static List<Point> Outline(double width, double height, double inset, double footprint, double band = 0)
    {
        var left = inset;
        var top = inset;
        var right = Math.Max(left, width - inset);
        var bottom = Math.Max(top, height - inset);
        var f = Math.Min(Math.Max(0, footprint), Math.Min(right - left, bottom - top) / 2);

        var points = new List<Point>((Segments + 1) * 4);
        AddCorner(points, left + f, top + f, f, -1, -1, fromVerticalEdge: false);
        AddCorner(points, left + f, bottom - f, f, -1, 1, fromVerticalEdge: true);
        AddCorner(points, right - f, bottom - f, f, 1, 1, fromVerticalEdge: false);
        AddCorner(points, right - f, top + f, f, 1, -1, fromVerticalEdge: true);

        return band > 0 ? ClipToTopBand(points, top + band) : points;
    }

    public static PathGeometry CreateGeometry(double width, double height, double inset, double footprint, double band = 0)
        => ToGeometry(Outline(width, height, inset, footprint, band));

    /// <summary>四分之一弧：φ = 0 落在竖边上，φ = π/2 落在横边上，(sx, sy) 是从圆心指向盒子角的方向。</summary>
    private static void AddCorner(List<Point> points, double cx, double cy, double f, double sx, double sy, bool fromVerticalEdge)
    {
        for (var i = 0; i <= Segments; i++)
        {
            var step = fromVerticalEdge ? i : Segments - i;
            var phi = step * Math.PI / (2 * Segments);
            var cos = Math.Cos(phi);
            var sin = Math.Sin(phi);
            var radius = f / Math.Pow(Math.Pow(cos, Exponent) + Math.Pow(sin, Exponent), 1 / Exponent);

            points.Add(new Point(cx + sx * radius * cos, cy + sy * radius * sin));
        }
    }

    private static List<Point> ClipToTopBand(List<Point> points, double limit)
    {
        var clipped = new List<Point>(points.Count + 2);

        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var aInside = a.Y <= limit;
            var bInside = b.Y <= limit;

            if (aInside)
                clipped.Add(a);

            if (aInside != bInside)
            {
                var t = (limit - a.Y) / (b.Y - a.Y);
                clipped.Add(new Point(a.X + (b.X - a.X) * t, limit));
            }
        }

        return clipped;
    }

    private static PathGeometry ToGeometry(List<Point> points)
    {
        var figure = new PathFigure { IsClosed = true, StartPoint = points[0] };

        var segment = new PolyLineSegment();
        for (var i = 1; i < points.Count; i++)
            segment.Points.Add(points[i]);
        figure.Segments.Add(segment);

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
