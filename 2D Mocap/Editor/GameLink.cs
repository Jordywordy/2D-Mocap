using System.Collections.Generic;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Mocap2D.Toolkit")]

namespace Mocap2D
{
    /// <summary>
    /// The place where another tool can put its own step into the window. The Metroidvania Toolkit uses it when it's in
    /// the project. Without it, everything else works the same.
    /// </summary>
    abstract class GameLink
    {
        public static GameLink Now;
        public abstract void Draw(MocapWindow window, Drawing drawing, List<Movement> movements);
    }
}
