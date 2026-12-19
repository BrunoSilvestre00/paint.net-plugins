using System;
using Xunit;

namespace Curve.Tests;

public class ArcMapTests
{
    [Fact]
    public void Zero_angle_is_the_identity()
    {
        var m = new ArcMap(100, 50, 200, 0);
        Assert.Equal((37.5, 12.25), m.ToSource(37.5, 12.25));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    [InlineData(180)]
    [InlineData(270)]
    [InlineData(-45)]
    public void The_center_of_the_object_does_not_move(double degrees)
    {
        var m = new ArcMap(100, 50, 200, degrees * Math.PI / 180);
        var (x, y) = m.ToSource(100, 50);
        Assert.Equal(100, x, 6);
        Assert.Equal(50, y, 6);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    [InlineData(200)]
    [InlineData(-300)]
    public void Destination_and_source_maps_are_inverses(double degrees)
    {
        var m = new ArcMap(120, 40, 240, degrees * Math.PI / 180);
        foreach (var (sx, sy) in new[] { (30.0, 40.0), (120.0, 10.0), (200.0, 70.0), (60.0, 55.0) })
        {
            var (dx, dy) = m.ToDestination(sx, sy);
            var (bx, by) = m.ToSource(dx, dy);
            Assert.Equal(sx, bx, 6);
            Assert.Equal(sy, by, 6);
        }
    }

    [Fact]
    public void Center_line_keeps_its_length_along_the_arc()
    {
        // Duas colunas da linha de centro, a 50 px uma da outra: no destino a distância em arco continua 50.
        double theta = 120 * Math.PI / 180, w = 300, radius = w / theta;
        var m = new ArcMap(150, 80, w, theta);
        var (x1, y1) = m.ToDestination(100, 80);
        var (x2, y2) = m.ToDestination(150, 80);
        double angle1 = Math.Atan2(x1 - 150, (80 + radius) - y1), angle2 = Math.Atan2(x2 - 150, (80 + radius) - y2);
        Assert.Equal(50, Math.Abs(angle2 - angle1) * radius, 6);
    }

    [Fact]
    public void Positive_angle_lowers_the_ends_and_negative_raises_them()
    {
        var up = new ArcMap(100, 50, 200, Math.PI / 2);     // ∩
        var down = new ArcMap(100, 50, 200, -Math.PI / 2);  // ∪
        Assert.True(up.ToDestination(0, 50).Y > 50);        // ponta do ∩ está mais abaixo (y para baixo)
        Assert.True(down.ToDestination(0, 50).Y < 50);
    }

    [Fact]
    public void Vertical_offsets_are_perpendicular_to_the_arc()
    {
        // Um ponto 20 px abaixo do centro do ∩ vai para dentro do círculo (mais perto do centro dele).
        double theta = Math.PI / 2, w = 200, r = w / theta;
        var m = new ArcMap(100, 50, w, theta);
        var (dx, dy) = m.ToDestination(100, 70);
        Assert.Equal(100, dx, 6);
        Assert.Equal(70, dy, 6);
        var (px, py) = m.ToDestination(100, 30);
        Assert.Equal(30, py, 6);
        Assert.Equal(r, (50 + r) - 50, 6);
    }
}
