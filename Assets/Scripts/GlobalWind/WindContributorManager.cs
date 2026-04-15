using System.Collections.Generic;
using UnityEngine;

namespace GlobalWindSystem
{
    [ExecuteAlways]
    public class WindContributorManager : MonoBehaviour
    {
        private static bool _shuttingDown = false;
        private static WindContributorManager s_Instance;

        private HashSet<WindContributorObject> m_Container = new HashSet<WindContributorObject>();
        private Dictionary<BaseWindContributor.WindContributorShape, int> m_shapeCounterDictionary =
            new Dictionary<BaseWindContributor.WindContributorShape, int>();
        private Dictionary<BaseWindContributor.WindCalculationType, int> m_calculationTypeDictionary =
            new Dictionary<BaseWindContributor.WindCalculationType, int>();

        public static WindContributorManager Instance
        {
            get
            {
                if (_shuttingDown)
                    return null;

                if (s_Instance != null)
                    return s_Instance;

                s_Instance = FindFirstObjectByType<WindContributorManager>();

                if (s_Instance == null)
                    s_Instance = new GameObject("Wind Contributor Manager").AddComponent<WindContributorManager>();

                return s_Instance;
            }
        }
        
        private void OnEnable() => _shuttingDown = false;
        private void OnApplicationQuit() => _shuttingDown = true;
        private void OnDestroy() => _shuttingDown = true;

        public static HashSet<WindContributorObject> Get()
        {
            var instance = Instance;
            return instance == null ? new HashSet<WindContributorObject>() : instance.m_Container;
        }

        public static int GetWindShapeCount(BaseWindContributor.WindContributorShape shape)
        {
            if (Instance == null) return 0;
            return Instance.m_shapeCounterDictionary.TryGetValue(shape, out int count) ? count : 0;
        }
        
        public static int GetWindCalculationTypeCount(BaseWindContributor.WindCalculationType calculationType)
        {
            if (Instance == null) return 0;
            return Instance.m_calculationTypeDictionary.TryGetValue(calculationType, out int count) ? count : 0;
        }

        public static bool Add(WindContributorObject obj)
        {
            var instance = Instance;
            if (instance == null) return false;

            instance.m_Container.Add(obj);

            if (obj.Shape != BaseWindContributor.WindContributorShape.None)
            {
                if (instance.m_shapeCounterDictionary.ContainsKey(obj.Shape))
                    instance.m_shapeCounterDictionary[obj.Shape]++;
                else
                    instance.m_shapeCounterDictionary.Add(obj.Shape, 1);
            }

            if (instance.m_calculationTypeDictionary.ContainsKey(obj.CalculationType))
                instance.m_calculationTypeDictionary[obj.CalculationType]++;
            else
                instance.m_calculationTypeDictionary.Add(obj.CalculationType, 1);

            return true;
        }

        public static void Remove(WindContributorObject obj)
        {
            var instance = Instance;
            if (instance == null) return;
            
            if (obj.Shape != BaseWindContributor.WindContributorShape.None)
            {
                if (instance.m_shapeCounterDictionary.ContainsKey(obj.Shape))
                    instance.m_shapeCounterDictionary[obj.Shape]--;
            }

            if (instance.m_calculationTypeDictionary.ContainsKey(obj.CalculationType))
                instance.m_calculationTypeDictionary[obj.CalculationType]--;

            instance.m_Container.Remove(obj);
        }
    }
}
