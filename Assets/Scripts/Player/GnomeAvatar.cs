using System.Collections.Generic;
using DwarfSimulator.Player.Interactor;
using UnityEngine;

namespace DwarfSimulator.Player
{
    /// <summary>
    /// Replaces the player's visual with the gnome model and animates its bones procedurally
    /// (idle, walk/run, jump/fall/landing, slopes, sitting, interaction reach).
    /// State is derived from the transform movement, so it works identically for remote players.
    /// </summary>
    [DefaultExecutionOrder(100)] // after FGroundRotator (order 0) so it reads the aligned rotation
    public class GnomeAvatar : MonoBehaviour
    {
        private const string ResourcePath = "Player/gnome";
        private static readonly Vector3 HeadToEyes = new Vector3(0f, 0.133f, 0.2125f);

        private static readonly string[] OptionalPartPrefixes =
            { "Beard_", "Brows_", "Eyes_", "Hair_", "Hat_", "Nose_", "Shoes_", "Teeth_", "Mustache" };

        [Header("Model")]
        [SerializeField] private GameObject modelPrefab;
        [SerializeField] private float modelScale = 1f;
        [SerializeField] private float modelYaw;
        [SerializeField] private bool seatedPreview;
        [SerializeField] private string[] visibleParts =
            { "Beard_Short", "Brows_Bushy", "Eyes_Round", "Hat_Pointy", "Nose_Round", "Shoes_Round" };

        [Header("Locomotion")]
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float runSpeed = 5f;
        [SerializeField] private float strideLength = 1.0f;
        [SerializeField] private float legSwing = 28f;
        [SerializeField] private float runLegSwing = 48f;
        [SerializeField] private float armSwing = 25f;
        [SerializeField] private float hipBob = 0.04f;
        [SerializeField, Range(0f, 0.2f)] private float footLift = 0.07f;
        [SerializeField, Range(0f, 8f)] private float upperBodySway = 2.5f;
        [SerializeField, Range(0f, 30f)] private float turnCounterRotation = 12f;

        [Header("Seated limbs")]
        [SerializeField, Min(1f)] private float armStretchLimit = 12f;

        [Header("Ground")]
        [SerializeField] private float groundCheckDistance = 0.35f;
        [SerializeField, Range(1f, 30f)] private float slopeFittingSpeed = 8f;
        [SerializeField, Range(0f, 90f)] private float maxSlopeTilt = 25f;
        [SerializeField, Min(0.1f)] private float jumpReferenceSpeed = 5f;

        [Header("Ragdoll")]
        [SerializeField, Range(20f, 85f)] private float ragdollSlopeAngle = 45f;
        [SerializeField, Min(0f)] private float ragdollRecoveryDelay = 0.8f;
        [SerializeField, Min(0f)] private float ragdollRecoveryBlendDuration = 0.6f;
        [SerializeField, Min(0.01f)] private float ragdollSplatDuration = 0.18f;

        private sealed class Bone
        {
            public Transform T;
            public Quaternion RestRotation;
            public Vector3 RestPosition;
            public int Depth;
        }

        private struct Pose
        {
            public float LUp, RUp, LKnee, RKnee, LegSpread;
            public float LArm, RArm, LElbow, RElbow, ArmSpread;
            public float Lean, Twist, HeadPitch, HipsY;
            public float ChestRoll, NeckYaw, HeadRoll, ShoulderRoll, LToe, RToe, LFootLift, RFootLift;

            public static Pose Lerp(in Pose a, in Pose b, float t)
            {
                return new Pose
                {
                    LUp = Mathf.Lerp(a.LUp, b.LUp, t), RUp = Mathf.Lerp(a.RUp, b.RUp, t),
                    LKnee = Mathf.Lerp(a.LKnee, b.LKnee, t), RKnee = Mathf.Lerp(a.RKnee, b.RKnee, t),
                    LegSpread = Mathf.Lerp(a.LegSpread, b.LegSpread, t),
                    LArm = Mathf.Lerp(a.LArm, b.LArm, t), RArm = Mathf.Lerp(a.RArm, b.RArm, t),
                    LElbow = Mathf.Lerp(a.LElbow, b.LElbow, t), RElbow = Mathf.Lerp(a.RElbow, b.RElbow, t),
                    ArmSpread = Mathf.Lerp(a.ArmSpread, b.ArmSpread, t),
                    Lean = Mathf.Lerp(a.Lean, b.Lean, t), Twist = Mathf.Lerp(a.Twist, b.Twist, t),
                    HeadPitch = Mathf.Lerp(a.HeadPitch, b.HeadPitch, t), HipsY = Mathf.Lerp(a.HipsY, b.HipsY, t),
                    ChestRoll = Mathf.Lerp(a.ChestRoll, b.ChestRoll, t),
                    NeckYaw = Mathf.Lerp(a.NeckYaw, b.NeckYaw, t),
                    HeadRoll = Mathf.Lerp(a.HeadRoll, b.HeadRoll, t),
                    ShoulderRoll = Mathf.Lerp(a.ShoulderRoll, b.ShoulderRoll, t),
                    LToe = Mathf.Lerp(a.LToe, b.LToe, t), RToe = Mathf.Lerp(a.RToe, b.RToe, t),
                    LFootLift = Mathf.Lerp(a.LFootLift, b.LFootLift, t),
                    RFootLift = Mathf.Lerp(a.RFootLift, b.RFootLift, t)
                };
            }
        }

        private sealed class LimbIk
        {
            public Transform Target;
            public Quaternion TargetRest;
            public float Weight;
            public bool ScaleCaptured;
            public Vector3 RootScale;
            public Vector3 EndScale;
        }

        private readonly LimbIk _lHandIk = new LimbIk();
        private readonly LimbIk _rHandIk = new LimbIk();
        private readonly LimbIk _lFootIk = new LimbIk();
        private readonly LimbIk _rFootIk = new LimbIk();
        private Transform _lHand, _rHand;

        private Player _player;
        private PlayerMouvement _movement;
        private Transform _model;
        private Quaternion _modelRestRotation = Quaternion.identity;
        private readonly List<Bone> _bones = new();
        private readonly RaycastHit[] _avatarGroundHits = new RaycastHit[64];
        private Bone _hips, _spine, _chest, _neck, _head;
        private Bone _lUpLeg, _rUpLeg, _lLowLeg, _rLowLeg, _lFoot, _rFoot;
        private Bone _lShoulder, _rShoulder, _lArm, _rArm, _lForeArm, _rForeArm, _lToe, _rToe;

        private float _speed;
        private float _verticalSpeed;
        private float _yawVelocity;
        private float _previousYaw;
        private float _slideLateral;
        private float _slidePhase;
        private float _phase;
        private float _moveBlend, _runBlend, _airBlend, _seatBlend, _slideBlend;
        private float _dragBlend, _dragMove, _forwardSpeed, _sideSpeed;
        private Draggable _dragged;
        private float _landing;
        private bool _wasGrounded = true;
        private bool _grounded = true;
        private bool _ragdolled;
        private bool _splatApplied;
        private float _splatBlend, _splatEase, _sprawl, _splatAge;
        private Vector3 _splatPoint;
        private Vector3 _splatNormal = Vector3.up;
        private Vector3 _modelRestPosition;
        private Quaternion _baseRelative = Quaternion.identity;
        private Quaternion _flatRotation = Quaternion.identity;
        private GnomeShards _shards;
        private Behaviour _groundRotator;
        private float _interactTime = -1f;
        private float _ragdollSafeTime;
        private float _airborneTime;
        private float _takeoff;
        private const float InteractDuration = 0.7f;
        private const float GripStretchLimit = 3f;
        private const float SplatGroundGap = 0.35f;
        private const float SplatThickness = 0.1f;
        private const float SplatWidth = 1.4f;
        private const float SplatLength = 1.05f;
        private const float SplatLift = 0.03f;
        private const float SplatSlideMinSlope = 0.2f;
        private const float SplatRayLift = 0.6f;
        private const float SplatRayDepth = 1.2f;
        private const float SplatMinNormalY = 0.5f;
        private const float ShatterOriginHeight = 0.4f;

        public bool HasModel => _model != null;
        public bool IsRagdolled => _ragdolled;
        public bool IsBroken => _shards != null;
        public float RagdollSlopeAngle => ragdollSlopeAngle;
        public Transform HeadBone => _head != null ? _head.T : null;

        public float ModelScale => _model != null ? _model.lossyScale.y : 1f;

        public bool TryGetEyeCenter(out Vector3 center)
        {
            center = default;
            if (_head == null)
                return false;
            center = _head.T.TransformPoint(HeadToEyes);
            return true;
        }

        private void Awake()
        {
            if (seatedPreview)
            {
                _model = FindEmbeddedModel();
                if (_model != null)
                {
                    _modelRestRotation = _model.localRotation;
                    CacheBones();
                    DisableAnimators();
                    Apply(SeatedPose());
                }
                return;
            }

            _player = GetComponent<Player>();
            _movement = GetComponent<PlayerMouvement>();
            Build();
            _samplePosition = transform.position;
            _sampleTime = Time.time;
            _previousYaw = transform.eulerAngles.y;
        }

        private void Build()
        {
            _model = FindEmbeddedModel();
            if (_model != null)
            {
                _model.localScale = Vector3.one * modelScale;
                _modelRestRotation = _model.localRotation;
                _modelRestPosition = _model.localPosition;
                CacheBones();
                DisableAnimators();
                EnsureGroundRotator();
                return;
            }

            GameObject prefab = modelPrefab != null ? modelPrefab : Resources.Load<GameObject>(ResourcePath);
            if (prefab == null)
            {
                Debug.LogError($"Gnome model not found at Resources/{ResourcePath}", this);
                return;
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                if (r is SkinnedMeshRenderer || r is MeshRenderer)
                    r.enabled = false;
            Animator legacy = GetComponent<Animator>();
            if (legacy != null)
                legacy.enabled = false;

            _model = Instantiate(prefab, transform).transform;
            _model.name = "GnomeVisual";
            _model.localPosition = Vector3.zero;
            _modelRestRotation = Quaternion.Euler(0f, modelYaw, 0f) * _model.localRotation;
            _model.localRotation = _modelRestRotation;
            _model.localScale = Vector3.one * modelScale;
            _modelRestPosition = _model.localPosition;

            ApplyParts();
            CacheBones();
            DisableAnimators();
            EnsureGroundRotator();
        }

        // A gnome placed directly in the player prefab (child containing the "Hips" bone).
        private Transform FindEmbeddedModel()
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Hips")
                    continue;
                Transform root = t;
                while (root.parent != null && root.parent != transform)
                    root = root.parent;
                return root.parent == transform ? root : null;
            }
            return null;
        }

        private void DisableAnimators()
        {
            foreach (Animator a in GetComponentsInChildren<Animator>(true))
                a.enabled = false;
        }

        private void ApplyParts()
        {
            foreach (Renderer r in _model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                bool optional = false;
                foreach (string prefix in OptionalPartPrefixes)
                    if (n.StartsWith(prefix, System.StringComparison.Ordinal))
                        optional = true;
                if (optional)
                    r.gameObject.SetActive(System.Array.IndexOf(visibleParts, n) >= 0);
            }
        }

        private void CacheBones()
        {
            var byName = new Dictionary<string, Transform>();
            foreach (Transform t in _model.GetComponentsInChildren<Transform>(true))
                byName.TryAdd(t.name, t);

            Bone Get(string boneName)
            {
                if (!byName.TryGetValue(boneName, out Transform t))
                {
                    Debug.LogWarning($"Gnome bone '{boneName}' not found", this);
                    return null;
                }
                int depth = 0;
                for (Transform p = t; p != _model; p = p.parent)
                    depth++;
                var bone = new Bone { T = t, RestRotation = t.localRotation, RestPosition = t.localPosition, Depth = depth };
                _bones.Add(bone);
                return bone;
            }

            _hips = Get("Hips");
            _spine = Get("Spine");
            _chest = Get("Chest");
            _neck = Get("Neck");
            _head = Get("Head");
            _lUpLeg = Get("UpperLeg.L");
            _rUpLeg = Get("UpperLeg.R");
            _lLowLeg = Get("LowerLeg.L");
            _rLowLeg = Get("LowerLeg.R");
            _lFoot = Get("Foot.L");
            _rFoot = Get("Foot.R");
            _lToe = Get("Toe.L");
            _rToe = Get("Toe.R");
            _lShoulder = Get("Shoulder.L");
            _rShoulder = Get("Shoulder.R");
            _lArm = Get("UpperArm.L");
            _rArm = Get("UpperArm.R");
            _lForeArm = Get("LowerArm.L");
            _rForeArm = Get("LowerArm.R");
            _bones.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            byName.TryGetValue("Hand.L", out _lHand);
            byName.TryGetValue("Hand.R", out _rHand);
        }

        public void PlayInteract() => _interactTime = 0f;

        public bool Shatter(Vector3 impactVelocity)
        {
            if (_model == null || _shards != null)
                return false;
            ResetSplat();
            _shards = new GnomeShards(transform, _model, _chest?.T, _head?.T, _lArm?.T, _lForeArm?.T, _rArm?.T,
                _rForeArm?.T, _lUpLeg?.T, _lLowLeg?.T, _rUpLeg?.T, _rLowLeg?.T);
            _shards.Break(impactVelocity, transform.position + Vector3.up * ShatterOriginHeight,
                PlayerDeathRules.ShatterBurst);
            return true;
        }

        public void Restore()
        {
            if (_shards == null)
                return;
            _shards.Dispose();
            _shards = null;
            ResetMotionState();
        }

        private void ResetMotionState()
        {
            _rawVelocity = Vector3.zero;
            _verticalSpeed = 0f;
            _prevFallSpeed = 0f;
            _speed = 0f;
            _landing = 0f;
            _takeoff = 0f;
            _airTime = 0f;
            _airborneTime = 0f;
            _grounded = true;
            _wasGrounded = true;
            _samplePosition = transform.position;
            _sampleTime = Time.time;
        }

        private void OnDestroy()
        {
            _shards?.Dispose();
            _shards = null;
        }

        public void SetLimbTargets(Transform leftHand, Transform rightHand, Transform leftFoot, Transform rightFoot)
        {
            AssignLimb(_lHandIk, leftHand);
            AssignLimb(_rHandIk, rightHand);
            AssignLimb(_lFootIk, leftFoot);
            AssignLimb(_rFootIk, rightFoot);
        }

        private static void AssignLimb(LimbIk limb, Transform target)
        {
            if (limb.Target == target)
                return;
            limb.Target = target;
            limb.TargetRest = target != null ? target.localRotation : Quaternion.identity;
            limb.Weight = 0f;
        }

        private void LateUpdate()
        {
            if (_model == null || _hips == null)
                return;

            if (seatedPreview)
            {
                ResetBones();
                Pose seatedPose = SeatedPose();
                seatedPose.ChestRoll = 0.6f * Mathf.Sin(Time.time * 1.7f);
                seatedPose.HeadPitch = 0.8f * Mathf.Sin(Time.time * 0.9f);
                Apply(seatedPose);
                return;
            }

            if (_shards != null)
                return;

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Track(dt);
            UpdateBlends(dt);
            UpdateSplat(dt);
            ResetBones();
            UpdateGroundRotator();

            Pose pose = Pose.Lerp(LocomotionPose(), SlidingPose(), _slideBlend);
            pose = Pose.Lerp(pose, AirPose(), _airBlend);
            pose = Pose.Lerp(pose, SeatedPose(), _seatBlend);
            ApplyDrag(ref pose);
            ApplyInteract(ref pose, dt);
            ApplyLanding(ref pose);
            pose = Pose.Lerp(pose, SplatPose(), Mathf.SmoothStep(0f, 1f, _sprawl));
            BeginSplat();
            Apply(pose);
            ApplyLimbIk(dt);
            ApplyDragGrip();
            PlaceSplat();
        }

        private void ApplyLimbIk(float dt)
        {
            float blend = 1f - Mathf.Exp(-10f * dt);
            bool seated = _player != null && _player.IsSeated;
            StepLimbWeight(_lHandIk, seated, blend);
            StepLimbWeight(_rHandIk, seated, blend);
            StepLimbWeight(_lFootIk, seated, blend);
            StepLimbWeight(_rFootIk, seated, blend);

            Quaternion frame = _model.rotation * Quaternion.Inverse(_modelRestRotation);
            Vector3 right = frame * Vector3.right;
            Vector3 up = frame * Vector3.up;
            Vector3 fwd = frame * Vector3.forward;

            SolveLimb(_lHandIk, _lArm, _lForeArm, _lHand, -up * 0.8f - right * 0.7f - fwd * 0.3f, false, armStretchLimit);
            SolveLimb(_rHandIk, _rArm, _rForeArm, _rHand, -up * 0.8f + right * 0.7f - fwd * 0.3f, false, armStretchLimit);
            SolveLimb(_lFootIk, _lUpLeg, _lLowLeg, _lFoot?.T, fwd + up * 0.2f - right * 0.15f, true, 1f);
            SolveLimb(_rFootIk, _rUpLeg, _rLowLeg, _rFoot?.T, fwd + up * 0.2f + right * 0.15f, true, 1f);
        }

        private void StepLimbWeight(LimbIk limb, bool seated, float blend)
        {
            float goal = seated && limb.Target != null ? 1f : 0f;
            limb.Weight = limb.Target == null ? 0f : Mathf.Lerp(limb.Weight, goal, blend);
        }

        private void SolveLimb(LimbIk limb, Bone root, Bone mid, Transform end, Vector3 pole, bool matchTargetTilt,
            float stretchLimit)
        {
            if (root == null || mid == null || end == null)
                return;

            if (!limb.ScaleCaptured)
            {
                limb.ScaleCaptured = true;
                limb.RootScale = root.T.localScale;
                limb.EndScale = end.localScale;
            }
            root.T.localScale = limb.RootScale;
            end.localScale = limb.EndScale;

            float weight = limb.Weight * _seatBlend;
            if (weight < 0.001f)
                return;

            Quaternion endRotation = end.rotation;
            float stretch = SolveTwoBone(root.T, mid.T, end, limb.Target.position, pole, weight, stretchLimit);
            if (stretch > 1.0001f)
            {
                Vector3 rootScale = limb.RootScale;
                Vector3 endScale = limb.EndScale;
                root.T.localScale = new Vector3(rootScale.x, rootScale.y * stretch, rootScale.z);
                end.localScale = new Vector3(endScale.x, endScale.y / stretch, endScale.z);
            }
            if (!matchTargetTilt)
                return;

            Transform parent = limb.Target.parent;
            Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
            Quaternion tilt = parentRotation * limb.Target.localRotation * Quaternion.Inverse(limb.TargetRest) *
                              Quaternion.Inverse(parentRotation);
            end.rotation = Quaternion.Slerp(endRotation, tilt * endRotation, weight);
        }

        private static float SolveTwoBone(Transform root, Transform mid, Transform end, Vector3 target,
            Vector3 pole, float weight, float stretchLimit)
        {
            Vector3 a = root.position;
            Vector3 b = mid.position;
            Vector3 c = end.position;
            float upper = Vector3.Distance(a, b);
            float lower = Vector3.Distance(b, c);
            Vector3 toTarget = target - a;
            if (upper < 1e-4f || lower < 1e-4f || toTarget.sqrMagnitude < 1e-8f)
                return 1f;

            float stretch = 1f;
            if (stretchLimit > 1f)
                stretch = Mathf.Clamp(toTarget.magnitude / (upper + lower), 1f, stretchLimit);
            upper *= stretch;
            lower *= stretch;

            Quaternion rootStart = root.rotation;
            Quaternion midStart = mid.rotation;
            Quaternion endStart = end.rotation;

            float distance = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(upper - lower) + 1e-3f,
                (upper + lower) * 0.9999f);
            Vector3 direction = toTarget.normalized;
            float cos = Mathf.Clamp((upper * upper + distance * distance - lower * lower) / (2f * upper * distance),
                -1f, 1f);
            float sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 side = Vector3.ProjectOnPlane(pole, direction);
            if (side.sqrMagnitude < 1e-6f)
                side = Vector3.ProjectOnPlane(b - a, direction);
            side.Normalize();

            Vector3 newMid = a + (direction * cos + side * sin) * upper;
            Vector3 newEnd = a + direction * distance;

            root.rotation = Quaternion.FromToRotation(b - a, newMid - a) * rootStart;
            Vector3 midToEnd = end.position - mid.position;
            mid.rotation = Quaternion.FromToRotation(midToEnd, newEnd - newMid) * mid.rotation;

            Quaternion rootSolved = root.rotation;
            Quaternion midSolved = mid.rotation;
            root.rotation = Quaternion.Slerp(rootStart, rootSolved, weight);
            mid.rotation = Quaternion.Slerp(midStart, midSolved, weight);
            end.rotation = endStart;
            return Mathf.Lerp(1f, stretch, weight);
        }

        private const float SampleWindow = 0.05f;
        private const float AirGrace = 0.08f;

        private Vector3 _samplePosition;
        private float _sampleTime;
        private Vector3 _rawVelocity;
        private float _airTime;

        private void Track(float dt)
        {
            bool seated = _player != null && _player.IsSeated;
            Vector3 position = transform.position;
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(_previousYaw, yaw) / dt;
            _previousYaw = yaw;
            _yawVelocity = Mathf.Lerp(_yawVelocity, yawRate, 1f - Mathf.Exp(-8f * dt));

            // Physics-driven movement is stepped, so velocity is measured over a window, not per frame.
            float elapsed = Time.time - _sampleTime;
            if (elapsed >= SampleWindow)
            {
                Vector3 delta = position - _samplePosition;
                _rawVelocity = delta.sqrMagnitude > 9f ? Vector3.zero : delta / elapsed;
                _samplePosition = position;
                _sampleTime = Time.time;
            }
            if (seated)
                _rawVelocity = Vector3.zero;

            float horizontal = new Vector2(_rawVelocity.x, _rawVelocity.z).magnitude;
            _speed = Mathf.Lerp(_speed, horizontal, 1f - Mathf.Exp(-8f * dt));
            _verticalSpeed = Mathf.Lerp(_verticalSpeed, _rawVelocity.y, 1f - Mathf.Exp(-12f * dt));
            Vector3 localVelocity = transform.InverseTransformDirection(
                new Vector3(_rawVelocity.x, 0f, _rawVelocity.z));
            _forwardSpeed = localVelocity.z;
            _sideSpeed = localVelocity.x;
            float lateralSlide = Mathf.Clamp(localVelocity.x / Mathf.Max(runSpeed, 0.1f), -1f, 1f);
            _slideLateral = Mathf.Lerp(_slideLateral, lateralSlide, 1f - Mathf.Exp(-5f * dt));

            _wasGrounded = _grounded;
            Vector3 origin = position + Vector3.up * 0.1f;
            bool hit = false;
            float closest = float.PositiveInfinity;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _avatarGroundHits,
                0.1f + groundCheckDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _avatarGroundHits[i];
                if (candidate.collider.transform == transform || candidate.collider.transform.IsChildOf(transform) ||
                    candidate.distance >= closest)
                    continue;
                closest = candidate.distance;
                hit = true;
            }
            bool rising = _verticalSpeed > 2.5f;
            _airTime = hit && !rising ? 0f : _airTime + dt;
            _grounded = _airTime < AirGrace;

            if (_grounded && !_wasGrounded)
            {
                _landing = Mathf.Clamp01(-_prevFallSpeed / 9f);
                _airborneTime = 0f;
            }
            else if (!_grounded)
            {
                _airborneTime += dt;
                if (_wasGrounded)
                    _takeoff = 1f;
            }
            if (!_grounded)
                _prevFallSpeed = _verticalSpeed;

            Vector3 recoveryNormal = Vector3.up;
            bool onGround = _movement != null && _movement.CheckGround(out recoveryNormal);
            float walkableAngle = _movement != null ? _movement.MaxWalkableSlopeAngle : ragdollSlopeAngle;
            bool steep = !seated && onGround && Vector3.Angle(recoveryNormal, Vector3.up) >= ragdollSlopeAngle;
            if (seated && _ragdolled)
                SetRagdoll(false);
            else if (steep)
            {
                _ragdollSafeTime = 0f;
                SetRagdoll(true);
            }
            else if (_ragdolled && onGround &&
                     Vector3.Angle(recoveryNormal, Vector3.up) <= walkableAngle)
            {
                _ragdollSafeTime += dt;
                if (_ragdollSafeTime >= ragdollRecoveryDelay)
                    SetRagdoll(false);
            }
            else if (_ragdolled)
                _ragdollSafeTime = 0f;
        }

        private float _prevFallSpeed;

        private void UpdateBlends(float dt)
        {
            bool seated = _player != null && _player.IsSeated;
            float k = 1f - Mathf.Exp(-12f * dt);
            _moveBlend = Mathf.Lerp(_moveBlend, Mathf.InverseLerp(0.15f, walkSpeed, _speed), k);
            _runBlend = Mathf.Lerp(_runBlend, Mathf.InverseLerp(walkSpeed, runSpeed, _speed), k);
            _airBlend = Mathf.Lerp(_airBlend, _grounded || seated ? 0f : 1f, 1f - Mathf.Exp(-(_grounded ? 14f : 20f) * dt));
            _seatBlend = Mathf.Lerp(_seatBlend, seated ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
            bool sliding = !seated && _movement != null && _movement.CheckGround(out Vector3 groundNormal) &&
                           Vector3.Angle(groundNormal, Vector3.up) > _movement.MaxWalkableSlopeAngle;
            _slideBlend = Mathf.Lerp(_slideBlend, sliding ? 1f : 0f, 1f - Mathf.Exp(-7f * dt));
            if (sliding)
                _slidePhase = Mathf.Repeat(_slidePhase + dt * Mathf.Lerp(2f, 7f,
                    Mathf.Clamp01(_speed / Mathf.Max(0.1f, runSpeed))), Mathf.PI * 2f);
            _landing = Mathf.MoveTowards(_landing, 0f, dt * 2.5f);
            _takeoff = Mathf.MoveTowards(_takeoff, 0f, dt * 3f);

            Draggable dragged = !seated && _player != null ? _player.Dragged : null;
            if (dragged != null)
                _dragged = dragged;
            _dragBlend = Mathf.Lerp(_dragBlend, dragged != null ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
            _dragMove = Mathf.Lerp(_dragMove,
                dragged != null ? Mathf.Clamp(_forwardSpeed / Mathf.Max(walkSpeed, 0.1f), -1f, 1f) : 0f, k);

            float cycleDirection = _dragBlend > 0.5f && _forwardSpeed < -0.1f ? -1f : 1f;
            float cycleRate = _speed / Mathf.Max(0.1f, strideLength * 2f);
            _phase = Mathf.Repeat(_phase + cycleDirection * cycleRate * dt * Mathf.PI * 2f, Mathf.PI * 2f);

            if (_interactTime >= 0f)
            {
                _interactTime += dt;
                if (_interactTime > InteractDuration)
                    _interactTime = -1f;
            }
        }

        private void ResetBones()
        {
            foreach (Bone b in _bones)
            {
                b.T.localRotation = b.RestRotation;
                b.T.localPosition = b.RestPosition;
            }
        }

        private const string GroundRotatorType = "FIMSpace.GroundFitter.FGroundRotator, Assembly-CSharp";

        // FGroundRotator lives in Assembly-CSharp (no asmdef), so it is configured by reflection.
        private void EnsureGroundRotator()
        {
            foreach (Behaviour b in _model.GetComponents<Behaviour>())
                if (b != null && b.GetType().Name == "FGroundRotator")
                {
                    _groundRotator = b;
                    return;
                }

            System.Type type = System.Type.GetType(GroundRotatorType);
            if (type == null)
            {
                Debug.LogWarning("FGroundRotator not found, slope alignment disabled", this);
                return;
            }

            _model.gameObject.SetActive(false);
            _groundRotator = (Behaviour)_model.gameObject.AddComponent(type);
            Set("RootTransform", transform);
            Set("TransformToRotate", _model);
            Set("GroundLayerMask", (LayerMask)Physics.DefaultRaycastLayers);
            Set("FittingSpeed", slopeFittingSpeed);
            Set("MaxForwardRotation", maxSlopeTilt);
            Set("MaxHorizontalRotation", maxSlopeTilt);
            Set("RelativeLookUp", false);
            Set("GlueToGround", false);
            _model.gameObject.SetActive(true);
        }

        private void Set(string field, object value) =>
            _groundRotator.GetType().GetField(field)?.SetValue(_groundRotator, value);

        private void UpdateGroundRotator()
        {
            if (_groundRotator == null)
                return;
            bool seated = _seatBlend > 0.5f;
            _groundRotator.enabled = !seated && !_splatApplied;
            if (seated)
                _model.localRotation = _modelRestRotation;
        }

        public void SetRagdoll(bool active)
        {
            if (_ragdolled == active || _model == null)
                return;

            _ragdolled = active;
            _ragdollSafeTime = 0f;
            if (active)
                return;

            _landing = 0f;
            _takeoff = 0f;
            if (_movement != null)
                _movement.OnRagdollEnded();
        }

        private void UpdateSplat(float dt)
        {
            bool grounded = false;
            if (_ragdolled || _splatBlend > 0f)
            {
                bool found = TryFindSplatGround(transform.position, out Vector3 point, out Vector3 normal);
                if (found)
                {
                    _splatPoint = point;
                    _splatNormal = normal;
                    grounded = Vector3.Dot(transform.position - point, normal) < SplatGroundGap;
                }
            }

            float target = _ragdolled && grounded ? 1f : 0f;
            _splatBlend = Mathf.MoveTowards(_splatBlend, target, dt / SplatDuration(target > _splatBlend));
            float sprawlTarget = _ragdolled ? 1f : 0f;
            _sprawl = Mathf.MoveTowards(_sprawl, sprawlTarget, dt / SplatDuration(sprawlTarget > _sprawl));
            _splatEase = Mathf.SmoothStep(0f, 1f, _splatBlend);
            _splatAge = _splatBlend >= 1f ? _splatAge + dt : 0f;
        }

        private bool TryFindSplatGround(Vector3 position, out Vector3 point, out Vector3 normal)
        {
            point = position;
            normal = Vector3.up;
            int count = Physics.RaycastNonAlloc(position + Vector3.up * SplatRayLift, Vector3.down,
                _avatarGroundHits, SplatRayLift + SplatRayDepth, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _avatarGroundHits[i];
                if (hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform) ||
                    hit.normal.y < SplatMinNormalY || hit.distance >= closest)
                    continue;
                closest = hit.distance;
                point = hit.point;
                normal = hit.normal;
                found = true;
            }
            return found;
        }

        private float SplatDuration(bool pressing) =>
            Mathf.Max(0.01f, pressing ? ragdollSplatDuration : ragdollRecoveryBlendDuration);

        private Quaternion SplatTargetRotation()
        {
            Vector3 normal = _splatNormal;
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, normal);
            Vector3 heading = downhill.magnitude > SplatSlideMinSlope
                ? downhill
                : Vector3.ProjectOnPlane(transform.forward, normal);
            if (heading.sqrMagnitude < 0.0001f)
                heading = Vector3.ProjectOnPlane(Vector3.forward, normal);
            return Quaternion.LookRotation(-normal, heading.normalized) * _modelRestRotation;
        }

        private void BeginSplat()
        {
            if (_splatBlend <= 0f)
            {
                if (_splatApplied)
                    EndSplat();
                return;
            }

            Quaternion target = SplatTargetRotation();
            if (!_splatApplied)
            {
                _splatApplied = true;
                _baseRelative = Quaternion.Inverse(transform.rotation) * _model.rotation;
                _flatRotation = target;
            }
            else
                _flatRotation = Quaternion.Slerp(_flatRotation, target, 1f - Mathf.Exp(-12f * Time.deltaTime));

            _model.localScale = Vector3.one * modelScale;
            _model.rotation = Quaternion.Slerp(transform.rotation * _baseRelative, _flatRotation, _splatEase);
        }

        private void PlaceSplat()
        {
            if (!_splatApplied)
                return;

            float wobble = Mathf.Exp(-8f * _splatAge) * Mathf.Sin(26f * _splatAge);
            var bodyScale = new Vector3(
                Mathf.Lerp(1f, SplatWidth, _splatEase),
                Mathf.Lerp(1f, SplatLength, _splatEase),
                Mathf.Lerp(1f, SplatThickness, _splatEase) * (1f + 0.5f * wobble));
            Vector3 local = Quaternion.Inverse(_modelRestRotation) * bodyScale;
            Vector3 scale = modelScale * new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));

            Vector3 hips = _model.InverseTransformPoint(_hips.T.position);
            Vector3 flatPosition = _splatPoint + _splatNormal * SplatLift - _model.rotation * Vector3.Scale(scale, hips);
            _model.position = Vector3.Lerp(transform.TransformPoint(_modelRestPosition), flatPosition, _splatEase);
            _model.localScale = scale;
        }

        private void EndSplat()
        {
            _splatApplied = false;
            _model.localScale = Vector3.one * modelScale;
            _model.localPosition = _modelRestPosition;
            _model.rotation = transform.rotation * _baseRelative;
        }

        private void ResetSplat()
        {
            _ragdolled = false;
            _splatBlend = 0f;
            _splatEase = 0f;
            _sprawl = 0f;
            _splatAge = 0f;
            if (_splatApplied)
                EndSplat();
            ResetBones();
        }

        private static Pose SplatPose() => new Pose { ArmSpread = 80f, LegSpread = 22f };

        private Pose LocomotionPose()
        {
            float s = Mathf.Sin(_phase);
            float c = Mathf.Cos(_phase);
            float swing = Mathf.Lerp(legSwing, runLegSwing, _runBlend) * _moveBlend;
            float arms = armSwing * (1f + _runBlend * 0.8f) * _moveBlend;
            float knee = (12f + 50f * _runBlend) * _moveBlend;
            float t = Time.time;
            float idle = 1f - _moveBlend;
            float breath = Mathf.Sin(t * 1.7f) * idle;
            float idleSway = Mathf.Sin(t * 0.83f + 0.6f) * idle;
            float turn = Mathf.Clamp(_yawVelocity / 240f, -1f, 1f);

            return new Pose
            {
                LUp = swing * s,
                RUp = -swing * s,
                LKnee = knee * Mathf.Max(0f, c) + 4f * _moveBlend + 3f * idle,
                RKnee = knee * Mathf.Max(0f, -c) + 4f * _moveBlend + 3f * idle,
                LArm = -arms * s,
                RArm = arms * s,
                LElbow = (10f + 40f * _runBlend) * _moveBlend + 4f * idle,
                RElbow = (10f + 40f * _runBlend) * _moveBlend + 4f * idle,
                ArmSpread = 2f * breath + 1.5f * idleSway,
                Lean = (3f + 12f * _runBlend) * _moveBlend + 1.2f * breath,
                Twist = 6f * s * _moveBlend + turn * turnCounterRotation,
                HeadPitch = -1.5f * breath + 0.5f * idleSway
                    + 2.5f * Mathf.Sin(_phase * 2f - 0.7f) * _moveBlend,
                HipsY = hipBob * Mathf.Cos(_phase * 2f) * _moveBlend + 0.006f * breath,
                ChestRoll = upperBodySway * Mathf.Sin(_phase * 2f) * _moveBlend + 1.5f * idleSway,
                NeckYaw = -turn * turnCounterRotation * 0.45f + 1.5f * idleSway,
                HeadRoll = -2f * Mathf.Sin(_phase * 2f) * _moveBlend + idleSway,
                ShoulderRoll = 3f * Mathf.Sin(_phase * 2f + Mathf.PI * 0.5f) * _moveBlend
                    + 1.5f * breath,
                LToe = 12f * Mathf.Max(0f, s) * _moveBlend,
                RToe = 12f * Mathf.Max(0f, -s) * _moveBlend,
                LFootLift = footLift * Mathf.Max(0f, s) * _moveBlend,
                RFootLift = footLift * Mathf.Max(0f, -s) * _moveBlend
            };
        }

        private Pose SlidingPose()
        {
            float balance = Mathf.Sin(_slidePhase) * Mathf.Clamp01(_speed / Mathf.Max(0.1f, runSpeed));
            float lateral = _slideLateral;
            float speed = Mathf.Clamp01(_speed / Mathf.Max(0.1f, runSpeed));
            return new Pose
            {
                LUp = 28f + 12f * balance + 8f * lateral,
                RUp = 42f - 10f * balance - 8f * lateral,
                LKnee = 52f + 14f * Mathf.Max(0f, balance),
                RKnee = 34f + 14f * Mathf.Max(0f, -balance),
                LArm = 35f + 22f * lateral + 10f * balance,
                RArm = 35f + 22f * lateral - 10f * balance,
                LElbow = 48f + 12f * Mathf.Max(0f, balance),
                RElbow = 48f + 12f * Mathf.Max(0f, -balance),
                ArmSpread = 48f + 12f * speed,
                Lean = -16f - 8f * speed,
                Twist = 12f * lateral + 7f * balance,
                HeadPitch = 12f + 7f * speed,
                HipsY = -0.045f,
                ChestRoll = -10f * lateral + 6f * balance,
                NeckYaw = -6f * lateral - 3f * balance,
                HeadRoll = 8f * lateral - 5f * balance,
                ShoulderRoll = 12f + 8f * balance,
                LToe = 14f,
                RToe = 14f,
                LFootLift = 0.025f * Mathf.Max(0f, balance),
                RFootLift = 0.025f * Mathf.Max(0f, -balance)
            };
        }

        private Pose AirPose()
        {
            float velocityPhase = Mathf.Clamp(_verticalSpeed / Mathf.Max(0.1f, jumpReferenceSpeed), -1f, 1f);
            float rising = Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, velocityPhase));
            float falling = Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, -velocityPhase));
            float apex = 1f - Mathf.Abs(velocityPhase);
            float airtime = Mathf.Clamp01(_airborneTime / 0.28f);
            float launch = Mathf.SmoothStep(0f, 1f, _takeoff);
            float flutter = Mathf.Sin(_airborneTime * 8f) * airtime;
            float tuck = Mathf.Max(apex, falling * 0.65f);
            return new Pose
            {
                LUp = 34f + 18f * launch + 18f * tuck + 10f * falling,
                RUp = 28f + 14f * launch + 24f * tuck + 16f * falling,
                LKnee = 48f + 28f * launch + 28f * tuck + 12f * falling,
                RKnee = 38f + 32f * launch + 34f * tuck + 18f * falling,
                LArm = 68f + 35f * launch + 26f * rising - 20f * falling + 8f * flutter,
                RArm = 78f + 30f * launch + 18f * rising - 12f * falling - 8f * flutter,
                LElbow = 36f + 20f * tuck + 14f * falling,
                RElbow = 42f + 18f * tuck + 18f * falling,
                ArmSpread = 22f + 20f * launch + 18f * apex + 28f * falling,
                Lean = 8f + 12f * launch + 6f * rising - 10f * falling,
                Twist = 8f * flutter + 5f * launch,
                HeadPitch = 8f + 10f * rising - 16f * falling,
                HipsY = 0.025f * tuck,
                ChestRoll = 6f * flutter,
                NeckYaw = -7f * flutter,
                HeadRoll = -8f * flutter + 4f * falling,
                ShoulderRoll = 12f + 12f * falling,
                LToe = 18f + 10f * tuck,
                RToe = 12f + 14f * tuck,
                LFootLift = 0.035f * (launch + tuck + falling),
                RFootLift = 0.045f * (launch + tuck + falling)
            };
        }

        private static Pose SeatedPose()
        {
            return new Pose
            {
                LUp = 88f, RUp = 88f, LKnee = 88f, RKnee = 88f,
                LArm = 50f, RArm = 50f, LElbow = 55f, RElbow = 55f,
                ArmSpread = 0f, Lean = 0f, Twist = 0f, HeadPitch = 0f, HipsY = 0f,
                ChestRoll = 0f, NeckYaw = 0f, HeadRoll = 0f, ShoulderRoll = 0f, LToe = 0f, RToe = 0f,
                LFootLift = 0f, RFootLift = 0f
            };
        }

        private void ApplyInteract(ref Pose pose, float dt)
        {
            if (_interactTime < 0f || _seatBlend > 0.5f)
                return;

            float bump = Mathf.Sin(Mathf.Clamp01(_interactTime / InteractDuration) * Mathf.PI);
            bump = Mathf.SmoothStep(0f, 1f, bump);
            pose.RArm = Mathf.Lerp(pose.RArm, 85f, bump);
            pose.RElbow = Mathf.Lerp(pose.RElbow, 25f, bump);
            pose.Lean += 8f * bump;
            pose.HeadPitch += 4f * bump;
        }

        private void ApplyDrag(ref Pose pose)
        {
            float b = _dragBlend * (1f - _seatBlend) * (1f - _airBlend);
            if (b < 0.001f)
                return;

            float push = Mathf.Max(0f, _dragMove);
            float pull = Mathf.Max(0f, -_dragMove);
            float side = Mathf.Clamp(_sideSpeed / Mathf.Max(walkSpeed, 0.1f), -1f, 1f);

            float arm = 76f + 10f * push - 6f * pull;
            float elbow = 18f + 22f * pull - 8f * push;
            pose.LArm = Mathf.Lerp(pose.LArm, arm, b);
            pose.RArm = Mathf.Lerp(pose.RArm, arm, b);
            pose.LElbow = Mathf.Lerp(pose.LElbow, elbow, b);
            pose.RElbow = Mathf.Lerp(pose.RElbow, elbow, b);
            pose.ArmSpread = Mathf.Lerp(pose.ArmSpread, 7f, b);
            pose.ShoulderRoll = Mathf.Lerp(pose.ShoulderRoll, 4f, b);
            pose.Lean = Mathf.Lerp(pose.Lean, 6f + 16f * push - 20f * pull, b);
            pose.HeadPitch = Mathf.Lerp(pose.HeadPitch, 5f + 4f * pull, b);
            pose.Twist = Mathf.Lerp(pose.Twist, -6f * side, b);
            pose.ChestRoll += 4f * side * b;
            pose.LegSpread = Mathf.Lerp(pose.LegSpread, 5f, b);
            pose.LKnee += 14f * b;
            pose.RKnee += 14f * b;
            pose.HipsY -= 0.04f * b;
        }

        private void ApplyDragGrip()
        {
            float weight = _dragBlend * (1f - _seatBlend) * (1f - _airBlend) * 0.9f;
            if (weight < 0.01f || _dragged == null || _model == null)
                return;

            Quaternion frame = _model.rotation * Quaternion.Inverse(_modelRestRotation);
            Vector3 right = frame * Vector3.right;
            Vector3 up = frame * Vector3.up;
            Vector3 fwd = frame * Vector3.forward;
            GripArm(_lArm, _lForeArm, _lHand, -up * 0.8f - right * 0.7f - fwd * 0.3f, fwd, up, weight);
            GripArm(_rArm, _rForeArm, _rHand, -up * 0.8f + right * 0.7f - fwd * 0.3f, fwd, up, weight);
        }

        private void GripArm(Bone root, Bone mid, Transform hand, Vector3 pole, Vector3 fwd, Vector3 up, float weight)
        {
            if (root == null || mid == null || hand == null)
                return;
            Vector3 reach = root.T.position + fwd * 0.25f - up * 0.15f;
            float stretch = SolveTwoBone(root.T, mid.T, hand, _dragged.GripPoint(reach), pole, weight, GripStretchLimit);
            if (stretch > 1.0001f)
            {
                Vector3 rootScale = root.T.localScale;
                Vector3 handScale = hand.localScale;
                root.T.localScale = new Vector3(rootScale.x, rootScale.y * stretch, rootScale.z);
                hand.localScale = new Vector3(handScale.x, handScale.y / stretch, handScale.z);
            }
        }

        private void ApplyLanding(ref Pose pose)
        {
            float dip = _landing * _landing * (3f - 2f * _landing);
            pose.HipsY -= 0.2f * dip;
            pose.LKnee += 52f * dip;
            pose.RKnee += 52f * dip;
            pose.LUp += 24f * dip;
            pose.RUp += 24f * dip;
            pose.LArm -= 18f * dip;
            pose.RArm -= 18f * dip;
            pose.Lean += 14f * dip;
            pose.HeadPitch += 7f * dip;
            pose.HeadRoll += 5f * dip;
            pose.ShoulderRoll += 12f * dip;
            pose.LToe += 10f * dip;
            pose.RToe += 10f * dip;
        }

        private void Apply(in Pose p)
        {
            Quaternion frame = _model.rotation * Quaternion.Inverse(_modelRestRotation);
            Vector3 right = frame * Vector3.right;
            Vector3 up = frame * Vector3.up;
            Vector3 fwd = frame * Vector3.forward;

            // Axis-agnostic rotations expressed in the model frame.
            // Limbs hanging down move forward with a negative rotation around "right".
            Quaternion Forward(float deg) => Quaternion.AngleAxis(-deg, right);
            Quaternion Backward(float deg) => Quaternion.AngleAxis(deg, right);

            Rotate(_hips, Quaternion.AngleAxis(p.Twist * 0.5f, up));
            if (_hips != null)
                _hips.T.position += up * p.HipsY * modelScale;

            Rotate(_spine, Backward(p.Lean * 0.6f) * Quaternion.AngleAxis(-p.Twist, up));
            Rotate(_chest, Backward(p.Lean * 0.4f) * Quaternion.AngleAxis(-p.Twist * 0.5f, up)
                * Quaternion.AngleAxis(p.ChestRoll, fwd));
            Rotate(_neck, Quaternion.AngleAxis(p.NeckYaw, up));
            Rotate(_head, Backward(p.HeadPitch - p.Lean * 0.5f)
                * Quaternion.AngleAxis(p.NeckYaw * 0.5f, up)
                * Quaternion.AngleAxis(p.HeadRoll, fwd));

            Rotate(_lUpLeg, Forward(p.LUp) * Quaternion.AngleAxis(p.LegSpread, fwd));
            Rotate(_rUpLeg, Forward(p.RUp) * Quaternion.AngleAxis(-p.LegSpread, fwd));
            Rotate(_lLowLeg, Backward(p.LKnee));
            Rotate(_rLowLeg, Backward(p.RKnee));
            // Keep feet roughly level with the ground while the legs swing.
            Rotate(_lFoot, Forward(p.LKnee * 0.4f - p.LUp * 0.3f));
            Rotate(_rFoot, Forward(p.RKnee * 0.4f - p.RUp * 0.3f));

            Rotate(_lShoulder, Quaternion.AngleAxis(p.ShoulderRoll, fwd));
            Rotate(_rShoulder, Quaternion.AngleAxis(-p.ShoulderRoll, fwd));
            Rotate(_lArm, Forward(p.LArm) * Quaternion.AngleAxis(p.ArmSpread, fwd));
            Rotate(_rArm, Forward(p.RArm) * Quaternion.AngleAxis(-p.ArmSpread, fwd));
            Rotate(_lForeArm, Forward(p.LElbow));
            Rotate(_rForeArm, Forward(p.RElbow));
            Rotate(_lToe, Forward(p.LToe));
            Rotate(_rToe, Forward(p.RToe));
            if (_lFoot != null && _lFoot.T.parent != null)
                _lFoot.T.localPosition += _lFoot.T.parent.InverseTransformVector(up * p.LFootLift * modelScale);
            if (_rFoot != null && _rFoot.T.parent != null)
                _rFoot.T.localPosition += _rFoot.T.parent.InverseTransformVector(up * p.RFootLift * modelScale);
        }

        // Applies a model-space world rotation on top of the bone's (already animated) parent chain.
        private static void Rotate(Bone bone, Quaternion worldDelta)
        {
            if (bone != null)
                bone.T.rotation = worldDelta * bone.T.rotation;
        }
    }
}
