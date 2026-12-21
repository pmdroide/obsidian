using Microsoft.Xna.Framework;

namespace Engine.Entities
{
    public abstract class TransformableObject
    {
        // Maps (Engine.Maps): the node this was generated from ("shop/walls", "trees#17"); null for hand-placed objects.
        public string MapNode;
        // Runtime only: what it was generated from and where it was put, to find later changes.
        internal string MapSignature;
        internal Vector3 MapPosition;
        internal System.Collections.Generic.List<string> MapComponents;

        public abstract Vector3 Position { get; set; }
        public abstract Vector3 Scale { get; set; }

        public abstract int Id { get; set; }
        public abstract Matrix RotationMatrix { get; set; }

        public abstract bool IsEnabled { get; set; }

        public abstract TransformableObject Clone { get; }

        public abstract string Name { get; set; }
    }
}