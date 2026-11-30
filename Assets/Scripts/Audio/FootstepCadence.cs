namespace DwarfSimulator.Audio
{
    // Distance, rather than input or rendered frame rate, drives the step rhythm.
    public sealed class FootstepCadence
    {
        private float _distance;
        private float _sinceStep = 1f;

        public void Reset()
        {
            _distance = 0f;
            _sinceStep = 1f;
        }

        public bool Advance(float distance, bool running, bool canStep, float dt)
        {
            _sinceStep += dt;
            if (!canStep || distance < 0f || distance > 2f || float.IsNaN(distance))
            {
                _distance = 0f;
                return false;
            }
            _distance += distance;
            float stride = running ? 1.8f : 1.35f;
            if (_distance < stride || _sinceStep < 0.16f)
                return false;
            _distance %= stride;
            _sinceStep = 0f;
            return true;
        }
    }
}
