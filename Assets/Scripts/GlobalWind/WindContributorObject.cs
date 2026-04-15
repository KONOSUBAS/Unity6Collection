using UnityEngine;
using UnityEngine.Serialization;

namespace GlobalWindSystem
{
    [ExecuteAlways]
    public class WindContributorObject : BaseWindContributor
    {
        [SerializeField] private bool windActivated = true;
        
        [Header("Box Wind Parameters")] 
        [SerializeField] private Vector3 boxWindLocalExtends = Vector3.one;
        public Vector3 BoxWindLocalExtends => boxWindLocalExtends;

        [Header("Sphere Wind Parameters")] 
        [SerializeField] private float sphereWindExtend = 1.0f;
        public float SphereWindExtend => sphereWindExtend * transform.localScale.z;
        public float SphereWindExtendSquared => SphereWindExtend * SphereWindExtend;

        [Header("Cylinder Wind Parameters")]
        [SerializeField] private Vector2 cylinderWindLocalExtends = Vector2.one;
        public Vector2 CylinderWindLocalExtends => cylinderWindLocalExtends;
        public Vector2 CylinderWindLocalExtendsRadiusSquared => 
            new Vector2(cylinderWindLocalExtends.x * cylinderWindLocalExtends.x, cylinderWindLocalExtends.y);

        [Header("Fixed Wind Calculation")]
        [SerializeField] private bool fixedWindIsLocal = true;
        [SerializeField] private Vector3 fixedWindVelocityLocal = new Vector3(1, 0, 0);
        [SerializeField] private Vector3 fixedWindVelocityGlobal = new Vector3(1, 0, 0);
        public bool FixedWindIsLocal => fixedWindIsLocal;
        public Vector3 FixedWindVelocityWorldSpace => 
            fixedWindIsLocal ? transform.TransformVector(fixedWindVelocityLocal) : fixedWindVelocityGlobal;

        [Header("Point-based Wind Calculation")]
        [SerializeField] private Vector3 centerPointLocal = Vector3.zero;
        [FormerlySerializedAs("maxWindSpeed")] [SerializeField] 
        private float pointBasedMaxWindSpeed = 1f;
        [FormerlySerializedAs("distanceDecayInfluence")] [SerializeField] 
        private float pointBasedDistanceDecayInfluence = 1.0f;
        public Vector3 CenterPointWorldSpace => transform.TransformPoint(centerPointLocal);
        public float PointBasedMaxWindSpeed => pointBasedMaxWindSpeed;
        public float PointBasedDistanceDecayInfluence => pointBasedDistanceDecayInfluence;
        public Vector4 PointBaseWindCalculationDataAlpha
        {
            get
            {
                var p = CenterPointWorldSpace;
                return new Vector4(p.x, p.y, p.z, PointBasedMaxWindSpeed);
            }
        }
        
        [Header("Axis-based Wind Calculation")] 
        [SerializeField] private Vector3 axisPointLocal = Vector3.zero;
        [SerializeField] private Vector3 axisDirectionLocal = Vector3.up;
        [SerializeField] private float axisDistanceDecayInfluence = 1.0f;
        [SerializeField] private float axisRotationVelocityMultiplier = 1.0f;

        public Vector4 AxisBaseWindCalculationDataAlpha
        {
            get
            {
                var p = transform.TransformPoint(axisPointLocal);
                return new Vector4(p.x, p.y, p.z, axisDistanceDecayInfluence);   
            }
        }
        public Vector4 AxisBaseWindCalculationDataBeta
        {
            get
            {
                axisDirectionLocal = axisDirectionLocal.normalized;
                var d = transform.TransformDirection(axisDirectionLocal);
                return new Vector4(d.x, d.y, d.z, axisRotationVelocityMultiplier);       
            }
        }

        private bool m_addedToManager = false;

        private void OnEnable() => AddToManager();
        private void Update() => AddToManager();
        private void OnDisable()
        {
            WindContributorManager.Remove(this);
            m_addedToManager = false;
        }

        private void OnValidate()
        {
            if (m_addedToManager)
            {
                WindContributorManager.Remove(this);
                m_addedToManager = false;
                AddToManager();
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!windActivated) return;
            DrawShapeGizmo(new Color(0.3f, 0.8f, 1f, 0.25f));
        }

        private void OnDrawGizmosSelected()
        {
            DrawShapeGizmo(new Color(0.3f, 0.8f, 1f, 0.8f));
            DrawCalculationGizmo();
        }

        private void DrawShapeGizmo(Color color)
        {
            Gizmos.color = color;
            float sm = sizeMult;
            switch (Shape)
            {
                case BaseWindContributor.WindContributorShape.Box:
                    Gizmos.matrix = transform.localToWorldMatrix;
                    Gizmos.DrawWireCube(Vector3.zero, BoxWindLocalExtends * sm);
                    Gizmos.matrix = Matrix4x4.identity;
                    break;
                case BaseWindContributor.WindContributorShape.Sphere:
                    Gizmos.DrawWireSphere(WindCenter, SphereWindExtend * sm);
                    break;
                case BaseWindContributor.WindContributorShape.Cylinder:
                {
                    var ext = CylinderWindLocalExtends;
                    float r = ext.x * sm;
                    float halfH = ext.y * sm / 2f;
                    Gizmos.matrix = transform.localToWorldMatrix;
                    DrawWireCylinderGizmo(Vector3.zero, r, halfH, color);
                    Gizmos.matrix = Matrix4x4.identity;
                    break;
                }
            }
        }

        private static void DrawWireCylinderGizmo(Vector3 center, float radius, float halfHeight, Color color)
        {
            var top = center + Vector3.up * halfHeight;
            var bot = center - Vector3.up * halfHeight;
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.matrix = Gizmos.matrix;
            UnityEditor.Handles.DrawWireDisc(top, Vector3.up, radius);
            UnityEditor.Handles.DrawWireDisc(bot, Vector3.up, radius);
            UnityEditor.Handles.matrix = Matrix4x4.identity;
            int segments = 4;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var offset = new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(top + offset, bot + offset);
            }
        }

        private void DrawCalculationGizmo()
        {
            float im = intensityMult;
            switch (CalculationType)
            {
                case BaseWindContributor.WindCalculationType.Fixed:
                {
                    var vel = FixedWindVelocityWorldSpace * im;
                    if (vel.sqrMagnitude < 0.001f) break;
                    var dir = vel.normalized;
                    float size = Mathf.Lerp(0.15f, 0.6f, Mathf.Clamp01(vel.magnitude / 5f));
                    UnityEditor.Handles.color = new Color(1f, 0.5f, 0f, 0.8f);
                    var rot = Quaternion.LookRotation(dir);
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    UnityEditor.Handles.ArrowHandleCap(id, WindCenter, rot, size, EventType.Repaint);
                    break;
                }
                case BaseWindContributor.WindCalculationType.Point:
                {
                    float speed = Mathf.Abs(PointBasedMaxWindSpeed * im);
                    float size = Mathf.Lerp(0.15f, 0.6f, Mathf.Clamp01(speed / 5f));
                    bool inward = PointBasedMaxWindSpeed * im < 0;
                    UnityEditor.Handles.color = new Color(1f, 1f, 0f, 0.7f);
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
                    foreach (var d in dirs)
                    {
                        var fromDir = inward ? d : -d;
                        UnityEditor.Handles.ArrowHandleCap(id, WindCenter + fromDir * size * 1.5f,
                            Quaternion.LookRotation(inward ? -d : d), size, EventType.Repaint);
                    }
                    break;
                }
                case BaseWindContributor.WindCalculationType.AxisVortex:
                {
                    var axisData = AxisBaseWindCalculationDataBeta;
                    var axisDir = new Vector3(axisData.x, axisData.y, axisData.z).normalized;
                    float velMult = axisData.w * im;
                    float sign = Mathf.Sign(velMult);
                    float size = Mathf.Lerp(0.1f, 0.4f, Mathf.Clamp01(Mathf.Abs(velMult) / 5f));
                    UnityEditor.Handles.color = new Color(0f, 0.5f, 1f, 0.8f);
                    UnityEditor.Handles.DrawLine(WindCenter - axisDir * 2f, WindCenter + axisDir * 2f, 3f);
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    Vector3 perp = Mathf.Abs(Vector3.Dot(axisDir, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                    Vector3 tangent = Vector3.Cross(axisDir, perp).normalized;
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = i * Mathf.PI * 0.5f;
                        var pt = WindCenter + (Mathf.Cos(angle) * tangent + Mathf.Sin(angle) * Vector3.Cross(axisDir, tangent)) * 0.5f;
                        var toPoint = (pt - WindCenter).normalized;
                        var swirl = Vector3.Cross(toPoint, axisDir) * sign;
                        UnityEditor.Handles.ArrowHandleCap(id, pt, Quaternion.LookRotation(swirl), size, EventType.Repaint);
                    }
                    break;
                }
            }
        }
#endif

        protected override void Init()
        {
            if (_initialized) return;
            _initialized = true;
        }

        protected override bool WindEnabled() => windActivated;

        private void AddToManager()
        {
            if (!m_addedToManager)
                m_addedToManager = WindContributorManager.Add(this);
        }
    }
}
