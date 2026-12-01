using UnityEngine;

#if QUEST
// Standalone ATT strips the EmitParams property methods. Its native particle
// fields and the matching override flags remain in the generated bindings.
internal struct WeatherParticle
{
    internal Vector3 position, velocity, rotation3D, angularVelocity3D;
    internal float startLifetime, startSize;
    internal Color startColor;

    public static implicit operator ParticleSystem.EmitParams(WeatherParticle particle)
    {
        var native = new ParticleSystem.Particle
        {
            m_Position = particle.position,
            m_Velocity = particle.velocity,
            m_Rotation = particle.rotation3D * Mathf.Deg2Rad,
            m_AngularVelocity = particle.angularVelocity3D * Mathf.Deg2Rad,
            m_StartLifetime = particle.startLifetime,
            m_Lifetime = particle.startLifetime,
            m_StartSize = Vector3.one * particle.startSize,
            m_StartColor = particle.startColor
        };
        return new ParticleSystem.EmitParams
        {
            m_Particle = native,
            m_PositionSet = true,
            m_VelocitySet = true,
            m_RotationSet = true,
            m_AngularVelocitySet = true,
            m_StartLifetimeSet = true,
            m_StartSizeSet = true,
            m_StartColorSet = true
        };
    }
}
#endif
