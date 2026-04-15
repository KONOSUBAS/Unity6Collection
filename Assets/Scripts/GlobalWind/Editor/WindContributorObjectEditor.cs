using UnityEditor;
using UnityEngine;

namespace GlobalWindSystem.Editor
{
    [CustomEditor(typeof(WindContributorObject))]
    public class WindContributorObjectEditor : UnityEditor.Editor
    {
        private WindContributorObject _windObject;
        private bool _cached = false;

        private SerializedProperty _windActivated;
        private SerializedProperty _intensityMult, _sizeMult, _shape, _calculateType;
        private SerializedProperty _boxWindLocalExtends, _sphereWindExtend, _cylinderWindLocalExtends;
        private SerializedProperty _fixedWindIsLocal, _fixedWindVelocityLocal, _fixedWindVelocityGlobal;
        private SerializedProperty _centerPointLocal, _pointBasedMaxWindSpeed, _pointBasedDistanceDecayInfluence;
        private SerializedProperty _axisPointLocal, _axisDirectionLocal, _axisDistanceDecayInfluence, _axisRotationVelocityMultiplier;

        public override void OnInspectorGUI()
        {
            Initialize();
            serializedObject.Update();

            EditorGUILayout.PropertyField(_windActivated, new GUIContent("Wind Activated"));
            EditorGUILayout.PropertyField(_shape, new GUIContent("Wind Shape"));
            EditorGUILayout.PropertyField(_calculateType, new GUIContent("Velocity Type"));
            EditorGUILayout.PropertyField(_intensityMult, new GUIContent("Intensity Multiplier"));
            EditorGUILayout.PropertyField(_sizeMult, new GUIContent("Size Multiplier"));

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                switch (_windObject.Shape)
                {
                    case BaseWindContributor.WindContributorShape.None:
                        EditorGUILayout.HelpBox("Please Choose A Wind Shape.", MessageType.Error);
                        break;
                    case BaseWindContributor.WindContributorShape.Box:
                        EditorGUILayout.PropertyField(_boxWindLocalExtends, new GUIContent("Box Extends"));
                        break;
                    case BaseWindContributor.WindContributorShape.Sphere:
                        EditorGUILayout.PropertyField(_sphereWindExtend, new GUIContent("Sphere Radius"));
                        break;
                    case BaseWindContributor.WindContributorShape.Cylinder:
                        EditorGUILayout.PropertyField(_cylinderWindLocalExtends, new GUIContent("Cylinder Extends (R, H)"));
                        break;
                }
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                switch (_windObject.CalculationType)
                {
                    case BaseWindContributor.WindCalculationType.Fixed:
                        EditorGUILayout.PropertyField(_fixedWindIsLocal, new GUIContent("Local Space"));
                        EditorGUILayout.PropertyField(
                            _windObject.FixedWindIsLocal ? _fixedWindVelocityLocal : _fixedWindVelocityGlobal,
                            new GUIContent("Velocity"));
                        break;
                    case BaseWindContributor.WindCalculationType.Point:
                        EditorGUILayout.PropertyField(_centerPointLocal, new GUIContent("Center (Local)"));
                        EditorGUILayout.PropertyField(_pointBasedMaxWindSpeed, new GUIContent("Max Speed"));
                        EditorGUILayout.PropertyField(_pointBasedDistanceDecayInfluence, new GUIContent("Distance Decay"));
                        break;
                    case BaseWindContributor.WindCalculationType.AxisVortex:
                        EditorGUILayout.PropertyField(_axisPointLocal, new GUIContent("Axis Position (Local)"));
                        EditorGUILayout.PropertyField(_axisDirectionLocal, new GUIContent("Axis Direction (Local)"));
                        EditorGUILayout.PropertyField(_axisDistanceDecayInfluence, new GUIContent("Distance Decay"));
                        EditorGUILayout.PropertyField(_axisRotationVelocityMultiplier, new GUIContent("Velocity Multiplier"));
                        break;
                }
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void Initialize()
        {
            if (_cached) return;
            _windObject = (WindContributorObject)target;

            _windActivated = serializedObject.FindProperty("windActivated");
            _intensityMult = serializedObject.FindProperty("intensityMult");
            _sizeMult = serializedObject.FindProperty("sizeMult");
            _shape = serializedObject.FindProperty("shape");
            _calculateType = serializedObject.FindProperty("calculateType");
            _boxWindLocalExtends = serializedObject.FindProperty("boxWindLocalExtends");
            _sphereWindExtend = serializedObject.FindProperty("sphereWindExtend");
            _cylinderWindLocalExtends = serializedObject.FindProperty("cylinderWindLocalExtends");
            _fixedWindIsLocal = serializedObject.FindProperty("fixedWindIsLocal");
            _fixedWindVelocityLocal = serializedObject.FindProperty("fixedWindVelocityLocal");
            _fixedWindVelocityGlobal = serializedObject.FindProperty("fixedWindVelocityGlobal");
            _centerPointLocal = serializedObject.FindProperty("centerPointLocal");
            _pointBasedMaxWindSpeed = serializedObject.FindProperty("pointBasedMaxWindSpeed");
            _pointBasedDistanceDecayInfluence = serializedObject.FindProperty("pointBasedDistanceDecayInfluence");
            _axisPointLocal = serializedObject.FindProperty("axisPointLocal");
            _axisDirectionLocal = serializedObject.FindProperty("axisDirectionLocal");
            _axisDistanceDecayInfluence = serializedObject.FindProperty("axisDistanceDecayInfluence");
            _axisRotationVelocityMultiplier = serializedObject.FindProperty("axisRotationVelocityMultiplier");
            _cached = true;
        }
    }
}
