using System.Collections.Generic;
using System.Drawing;

namespace VCXP
{
    public enum ElementType
    {
        H,  // Hydrogen (1 bond)
        O,  // Oxygen (2 bonds)
        N,  // Nitrogen (3 bonds)
        C,  // Carbon (4 bonds)
        Cl, // Chlorine (1 bond)
        S,  // Sulfur (2 bonds)
        Co, // Cobalt (2 bonds)
        Na, // Sodium (1 bond)
        Zn, // Zinc (2 bonds)
        P,  // Phosphorus (3 bonds)
        Al, // Aluminium (3 bonds)
        U,  // Uranium (6 bonds)
        F,  // Fluorine (1 bond)
        Si  // Silicon (4 bonds)
    }

    public class Atom
    {
        public ElementType Type { get; set; }
        public string Symbol => Type.ToString();
        public float X { get; set; }
        public float Y { get; set; }
        public float Radius { get; set; }
        public Color Color { get; set; }
        public int MaxBonds { get; set; }

        // Metals (Co, Na, Zn, Al, U) can't bond with each other; they bounce off instead
        public bool IsMetal => Type == ElementType.Co || Type == ElementType.Na || Type == ElementType.Zn
                               || Type == ElementType.Al || Type == ElementType.U;

        // Velocity used for the bounce effect
        public float VX { get; set; }
        public float VY { get; set; }
        
        public List<Atom> ConnectedAtoms { get; set; } = new List<Atom>();
        public int CurrentBonds => ConnectedAtoms.Count;

        public Atom(ElementType type, float x, float y)
        {
            Type = type;
            X = x;
            Y = y;

            switch (type)
            {
                case ElementType.H:
                    Radius = 18f;
                    Color = Color.WhiteSmoke;
                    MaxBonds = 1;
                    break;
                case ElementType.O:
                    Radius = 26f;
                    Color = Color.Crimson;
                    MaxBonds = 2;
                    break;
                case ElementType.N:
                    Radius = 28f;
                    Color = Color.RoyalBlue;
                    MaxBonds = 3;
                    break;
                case ElementType.C:
                    Radius = 30f;
                    Color = Color.DimGray;
                    MaxBonds = 4;
                    break;
                case ElementType.Cl:
                    Radius = 29f;
                    Color = Color.ForestGreen; // Green for chlorine
                    MaxBonds = 1;
                    break;
                case ElementType.S:
                    Radius = 32f;
                    Color = Color.Goldenrod; // Yellow/orange for sulfur
                    MaxBonds = 2;
                    break;
                case ElementType.Co:
                    Radius = 31f;
                    Color = Color.SteelBlue; // Blue-ish for cobalt
                    MaxBonds = 2;
                    break;
                case ElementType.Na:
                    Radius = 34f;
                    Color = Color.MediumPurple; // Violet for sodium
                    MaxBonds = 1;
                    break;
                case ElementType.Zn:
                    Radius = 31f;
                    Color = Color.LightSlateGray; // Bluish-gray for zinc
                    MaxBonds = 2;
                    break;
                case ElementType.P:
                    Radius = 31f;
                    Color = Color.DarkOrange; // Orange for phosphorus
                    MaxBonds = 3;
                    break;
                case ElementType.Al:
                    Radius = 33f;
                    Color = Color.FromArgb(191, 166, 166); // Silvery pink-gray for aluminium
                    MaxBonds = 3;
                    break;
                case ElementType.U:
                    Radius = 36f;
                    Color = Color.Teal; // Teal for uranium
                    MaxBonds = 6;
                    break;
                case ElementType.F:
                    Radius = 24f;
                    Color = Color.YellowGreen; // Light green for fluorine
                    MaxBonds = 1;
                    break;
                case ElementType.Si:
                    Radius = 32f;
                    Color = Color.Peru; // Tan/brown for silicon
                    MaxBonds = 4;
                    break;
            }
        }

        public bool Contains(PointF point)
        {
            float dx = point.X - X;
            float dy = point.Y - Y;
            return (dx * dx + dy * dy) <= (Radius * Radius);
        }

        public float DistanceTo(Atom other)
        {
            float dx = other.X - X;
            float dy = other.Y - Y;
            return (float)System.Math.Sqrt(dx * dx + dy * dy);
        }
    }
}