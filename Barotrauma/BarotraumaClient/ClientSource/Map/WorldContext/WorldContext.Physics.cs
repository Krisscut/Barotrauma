// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable disable

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal Lights.LightManager LightManager { get; set; }

        internal Particles.ParticleManager ParticleManager { get; set; }
    }
}
