using UnityEngine;

namespace DwarfSimulator.Car.Controller
{
    [DisallowMultipleComponent]
    public class Wheel : MonoBehaviour
    {
        public enum HitDetectionType
        {
            Ray,
            Sphere,
        }

        [SerializeField] private HitDetectionType _hitDetectionType = HitDetectionType.Ray;

        [SerializeField] private LayerMask _layerMask = Physics.DefaultRaycastLayers;
        [SerializeField] private QueryTriggerInteraction _queryTriggerInteraction = QueryTriggerInteraction.Ignore;

        [SerializeField, Min(0f)] private float _suspensionStroke = 0.1f;
        [SerializeField, Min(0f)] private float _suspensionSpring = 40000f;
        [SerializeField, Min(0f)] private float _suspensionDamper = 2000f;

        [SerializeField, Min(0.001f)] private float _radius = 0.3f;
        [SerializeField] private float _width = 0.2f;

        [SerializeField, Range(-45f, 45f)] private float _camberAngle = 0f;

        [SerializeField] private float _groundOffset = 0f;
        
        [SerializeField] private Transform _model;

        [SerializeField, Min(8f)] private const int _gizmosSmoothness = 16;

        private Rigidbody _rigidbody;

        private float _suspensionCompression;
        private float _prevSuspensionCompression;

        private bool _grounded;
        private RaycastHit _hitInfo;

        private float _steerAngle;

        private float _angle;
        private float _angularVelocity;

        private Vector3 _totalForce;

        private Vector3 _lastCenter;
        private bool _hasLastCenter;

        public float SteerAngle
        {
            get => _steerAngle;
            set => _steerAngle = value;
        }

        public float SuspensionLength => _suspensionStroke - _suspensionCompression;

        public float WorldRadius => _radius * Mathf.Abs(transform.lossyScale.y);

        public float SuspensionStroke
        {
            get => _suspensionStroke;
            set => _suspensionStroke = value;
        }

        public float SuspensionSpring
        {
            get => _suspensionSpring;
            set => _suspensionSpring = value;
        }

        public float SuspensionDamper
        {
            get => _suspensionDamper;
            set => _suspensionDamper = value;
        }

        public float Radius
        {
            get => _radius;
            set => _radius = value;
        }

        public float Width
        {
            get => _width;
            set => _width = value;
        }

        public bool Grounded => _grounded;

        public RaycastHit HitInfo => _hitInfo;

        public Vector3 Forward => Quaternion.AngleAxis(_steerAngle, transform.up) * transform.forward;

        public Vector3 Center => transform.position - transform.up * SuspensionLength;
        
        public Quaternion Rotation => transform.rotation
            * Quaternion.Euler(0f, _steerAngle, 0f)
            * Quaternion.Euler(0f, 0f, FixedCamberAngle)
            * Quaternion.Euler(_angle, 0f, 0f);
        
        public float FixedCamberAngle => -Mathf.Sign(transform.localPosition.x) * _camberAngle;

        public float GroundOffset
        {
            get => _groundOffset;
            set => _groundOffset = value;
        }

        public Transform Model
        {
            get => _model;
            set => _model = value;
        }

        private void Awake()
        {
            _rigidbody = GetComponentInParent<Rigidbody>();
        }

        private void FixedUpdate()
        {
            _totalForce = Vector3.zero;

            CheckGrounded();

            UpdateSuspensionCompression();

            AddSuspensionForce();
        }

        private void LateUpdate()
        {
            UpdateModel();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, Center);

            var originalMat = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(Center, Rotation, Vector3.one);

            switch (_hitDetectionType)
            {
                case HitDetectionType.Ray:
                    DrawWheelWithGizmos();
                    break;

                case HitDetectionType.Sphere:
                    Gizmos.DrawWireSphere(Vector3.zero, WorldRadius);
                    break;
            }

            Gizmos.matrix = originalMat;

            if (_grounded)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawRay(_hitInfo.point, _totalForce * 0.0001f);
            }
        }

        private void DrawWheelWithGizmos()
        {
            for (var i = 0; i < _gizmosSmoothness; i++)
            {
                var r1 = 2f * Mathf.PI * (float)i / (float)_gizmosSmoothness;
                var r2 = 2f * Mathf.PI * (float)(i + 1) / (float)_gizmosSmoothness;
                var lp1 = GetLocalPointOnWheelCircumference(r1);
                var lp2 = GetLocalPointOnWheelCircumference(r2);
                Gizmos.DrawLine(lp1, lp2);
            }
        }

        private Vector3 GetLocalPointOnWheelCircumference(float angleInRadian)
        {
            return new Vector3(
                0f,
                Mathf.Sin(angleInRadian) * WorldRadius,
                -Mathf.Cos(angleInRadian) * WorldRadius);
        }
        
        private void CheckGrounded()
        {
            switch (_hitDetectionType)
            {
                case HitDetectionType.Ray:
                    _grounded = Physics.Raycast(
                        transform.position,
                        -transform.up,
                        out _hitInfo,
                        _suspensionStroke + WorldRadius * Mathf.Cos(_camberAngle * Mathf.Deg2Rad),
                        _layerMask,
                        _queryTriggerInteraction);
                    break;

                case HitDetectionType.Sphere:
                    _grounded = Physics.SphereCast(
                        transform.position + transform.up * WorldRadius,
                        WorldRadius,
                        -transform.up,
                        out _hitInfo,
                        _suspensionStroke + WorldRadius,
                        _layerMask,
                        _queryTriggerInteraction);
                    break;
            }
        }

        private void UpdateSuspensionCompression()
        {
            _prevSuspensionCompression = _suspensionCompression;

            if (_grounded)
            {
                var dist = _hitDetectionType == HitDetectionType.Ray ? WorldRadius * Mathf.Cos(_camberAngle * Mathf.Deg2Rad) : WorldRadius;
                _suspensionCompression = _suspensionStroke - (_hitInfo.distance + _groundOffset - dist);
            }
            else
            {
                _suspensionCompression = 0f;
            }
        }
        
        private void AddSuspensionForce()
        {
            if (!_grounded)
            {
                return;
            }

            var springForce = _suspensionSpring * _suspensionCompression;

            var susVel = (_suspensionCompression - _prevSuspensionCompression) / Time.fixedDeltaTime;
            var damperForce = _suspensionDamper * susVel;

            var force = springForce + damperForce;
            if (force < 0f)
            {
                force = 0f;
            }

            var forceVec = transform.up * force;
            _rigidbody.AddForceAtPosition(forceVec, _hitInfo.point);

            _totalForce += forceVec;
        }

        private void UpdateModel()
        {
            if (_model == null)
            {
                return;
            }

            var center = Center;
            var dt = Time.deltaTime;

            if (_grounded && dt > 0f)
            {
                Vector3 vel;
                if (_rigidbody.isKinematic)
                {
                    vel = _hasLastCenter ? (center - _lastCenter) / dt : Vector3.zero;
                }
                else
                {
                    vel = _rigidbody.GetPointVelocity(_hitInfo.point);

                    if (_hitInfo.collider != null && _hitInfo.collider.attachedRigidbody != null)
                    {
                        var contactVel = _hitInfo.collider.attachedRigidbody.GetPointVelocity(_hitInfo.point);
                        vel -= contactVel;
                    }
                }

                var forwardVel = Vector3.Dot(vel, Forward);

                _angularVelocity = forwardVel / WorldRadius;
            }

            _lastCenter = center;
            _hasLastCenter = true;

            _angle = Mathf.Repeat(_angle + _angularVelocity * dt * Mathf.Rad2Deg, 360f);

            _model.position = center;
            _model.rotation = Rotation;
        }
    }
}