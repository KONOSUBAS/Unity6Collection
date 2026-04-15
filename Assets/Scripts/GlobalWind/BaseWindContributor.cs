using UnityEngine;

namespace GlobalWindSystem
{
    public abstract class BaseWindContributor : MonoBehaviour
    {
        [Header("Basic Parameters")] 
        public float intensityMult = 1.0f;
        public float sizeMult = 1.0f;
        
        public Vector3 WindCenter => transform.position;
        public Matrix4x4 WindTransformLocalToWorld => transform.localToWorldMatrix;
        public Matrix4x4 WindTransformWorldToLocal => transform.worldToLocalMatrix;

        public enum WindContributorShape { None, Box, Sphere, Cylinder }
        public enum WindCalculationType { Fixed, Point, AxisVortex }

        [SerializeField] private WindContributorShape shape = WindContributorShape.None;
        [SerializeField] private WindCalculationType calculateType = WindCalculationType.Fixed;
        
        protected bool _initialized = false;

        public bool IsOn
        {
            get
            {
                if (!isActiveAndEnabled)
                    return false;
                Init();
                return WindEnabled();
            }
        }
        
        public WindContributorShape Shape 
        {
            get 
            { 
                Init();
                return shape; 
            }
        }
        
        public WindCalculationType CalculationType
        {
            get 
            { 
                Init();
                return calculateType; 
            }
        }

        protected abstract void Init();
        protected abstract bool WindEnabled();
    }
}
