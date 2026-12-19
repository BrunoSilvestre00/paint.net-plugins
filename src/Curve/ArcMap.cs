using System;

namespace Curve;

/// <summary>
/// Dobra uma imagem ao redor de um círculo (como texto em arco). A linha de centro do objeto vira um arco
/// de círculo que mantém o comprimento: a largura W da imagem ocupa um arco de <c>θ</c> radianos, então o
/// raio é R = W/|θ|. Cada coluna vira uma reta radial, por isso as letras giram junto com o arco.
/// θ &gt; 0 faz um arco "∩" (as pontas descem); θ &lt; 0 faz "∪". Pura, sem Paint.NET.
/// </summary>
internal readonly struct ArcMap
{
    private readonly double cx, cy, radius, sign;
    private readonly bool identity;

    /// <param name="centerX">x do meio do objeto (a coluna que fica no topo/fundo do arco).</param>
    /// <param name="centerY">y da linha de centro do objeto (a que mantém o comprimento).</param>
    /// <param name="width">Largura do objeto, em px.</param>
    /// <param name="angleRadians">Abertura total do arco que a largura ocupa (positivo = ∩).</param>
    public ArcMap(double centerX, double centerY, double width, double angleRadians)
    {
        cx = centerX; cy = centerY;
        identity = Math.Abs(angleRadians) < 1e-5 || width <= 0;
        radius = identity ? 1 : width / Math.Abs(angleRadians);
        sign = angleRadians >= 0 ? 1 : -1;
    }

    /// <summary>Destino -> origem: dado um ponto da imagem final, onde ele está na imagem original.</summary>
    public (double X, double Y) ToSource(double px, double py)
    {
        if (identity) return (px, py);

        double ox = cx, oy = cy + sign * radius;          // centro do círculo
        double vx = px - ox, vy = sign * (oy - py);        // vy > 0 do lado do arco, para os dois sentidos
        double rho = Math.Sqrt(vx * vx + vy * vy);
        double phi = Math.Atan2(vx, vy);                   // ângulo a partir do eixo que passa pelo centro do objeto

        return (cx + phi * radius, cy + sign * (radius - rho));
    }

    /// <summary>Origem -> destino (usado só nos testes e para calcular a área tocada).</summary>
    public (double X, double Y) ToDestination(double sx, double sy)
    {
        if (identity) return (sx, sy);

        double phi = (sx - cx) / radius;
        double rho = radius - sign * (sy - cy);
        double oy = cy + sign * radius;
        return (cx + rho * Math.Sin(phi), oy - sign * rho * Math.Cos(phi));
    }
}
