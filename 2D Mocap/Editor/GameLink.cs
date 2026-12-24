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

        /// <summary>The weapons of the game: a name, and a picture that points up with its pivot where it's held.</summary>
        public virtual List<(string name, UnityEngine.Sprite picture)> Weapons() => null;

        public abstract void Draw(MocapWindow window, Drawing drawing, List<Movement> movements);
    }
}
