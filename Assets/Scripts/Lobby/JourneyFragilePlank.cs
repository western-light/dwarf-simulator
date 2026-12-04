using DwarfSimulator.Car;
using UnityEngine;
using Gnome = DwarfSimulator.Player.Player;

namespace DwarfSimulator.Lobby
{
    // Sits above one bridge plank: anything heavy that touches it starts a short crack, then the plank drops.
    // Every peer runs it from its own view of cars and gnomes; planks always come back so routes never close.
    internal sealed class JourneyFragilePlank : MonoBehaviour
    {
        private enum State { Intact, Cracking, Falling, Gone, Returning }

        private Transform _plank;
        private Collider _solid;
        private Renderer _renderer;
        private Vector3 _homePosition;
        private Quaternion _homeRotation;
        private Vector3 _homeScale;
        private float _delay, _respawn, _timer;
        private Rigidbody _body;
        private State _state;

        internal void Configure(Transform plank, float delay, float respawn)
        {
            _plank = plank;
            _solid = plank.GetComponent<Collider>();
            _renderer = plank.GetComponent<Renderer>();
            _homePosition = plank.localPosition;
            _homeRotation = plank.localRotation;
            _homeScale = plank.localScale;
            _delay = delay;
            _respawn = respawn;
        }

        private void OnTriggerEnter(Collider other) => Touch(other);
        private void OnTriggerStay(Collider other) => Touch(other);

        private void Touch(Collider other)
        {
            if (_state != State.Intact || !_plank) return;
            bool heavy = (other.attachedRigidbody && other.attachedRigidbody.GetComponent<CarPlace>()) ||
                other.GetComponentInParent<Gnome>();
            if (!heavy) return;
            _state = State.Cracking;
            _timer = _delay;
        }

        private void Update()
        {
            if (!_plank) return;
            switch (_state)
            {
                case State.Cracking:
                    _timer -= Time.deltaTime;
                    float shake = Mathf.Lerp(.06f, .015f, _timer / Mathf.Max(.01f, _delay));
                    _plank.localPosition = _homePosition + new Vector3(Random.Range(-shake, shake),
                        Random.Range(-shake, 0f), Random.Range(-shake, shake));
                    _plank.localRotation = _homeRotation * Quaternion.Euler(Random.Range(-4f, 4f), 0f, Random.Range(-5f, 5f));
                    if (_timer <= 0f) Drop();
                    break;
                case State.Falling:
                    _timer -= Time.deltaTime;
                    if (_timer > 0f) break;
                    if (_body) Destroy(_body);
                    _body = null;
                    _renderer.enabled = false;
                    _solid.enabled = false;
                    _state = State.Gone;
                    _timer = _respawn;
                    break;
                case State.Gone:
                    _timer -= Time.deltaTime;
                    if (_timer > 0f) break;
                    _plank.localPosition = _homePosition;
                    _plank.localRotation = _homeRotation;
                    _plank.localScale = Vector3.zero;
                    _renderer.enabled = true;
                    _state = State.Returning;
                    _timer = 0f;
                    break;
                case State.Returning:
                    _timer += Time.deltaTime / .6f;
                    _plank.localScale = Vector3.Lerp(Vector3.zero, _homeScale, Mathf.SmoothStep(0f, 1f, _timer));
                    if (_timer < 1f) break;
                    _plank.localScale = _homeScale;
                    _solid.enabled = true;
                    _state = State.Intact;
                    break;
            }
        }

        private void Drop()
        {
            _plank.localPosition = _homePosition;
            _plank.localRotation = _homeRotation;
            _body = _plank.gameObject.AddComponent<Rigidbody>();
            _body.mass = 40f;
            _body.AddTorque(Random.onUnitSphere * 3f, ForceMode.VelocityChange);
            _body.linearVelocity = Vector3.down * 1.5f;
            _state = State.Falling;
            _timer = 4f;
        }
    }
}
