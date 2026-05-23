using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class DynamicObstacleManager : MonoBehaviour
    {
        [Header("Detection")]
        public DynamicObstacleDetector obstacleDetector;

        [Header("Path Replanning")]
        [Tooltip("Enable automatic path replanning")]
        public bool autoReplanning = true;

        [Tooltip("Minimum time between replanning attempts")]
        public float replanningCooldown = 1f;

        [Tooltip("Obstacle proximity threshold for path blocking")]
        public float pathBlockThreshold = 0.3f;

        [Header("Map Dependencies")]
        public MapLoader mapLoader;
        public PathRenderer pathRenderer;

        [Header("Debug")]
        public bool showDebugInfo = true;

        private AStarPathfinder pathfinder;
        private List<Vector3> currentPath;
        private Vector3 currentStart;
        private Vector3 currentEnd;
        private float lastReplanningTime;
        private bool isReplanning = false;
        private bool isInitialized = false;

        public event Action<List<Vector3>> OnPathReplanned;
        public event Action<int> OnObstacleCountChanged;

        public int ActiveObstacleCount => obstacleDetector?.ActiveObstacles.Count ?? 0;

        private void Awake()
        {
            InitializeComponents();
        }

        private void InitializeComponents()
        {
            if (obstacleDetector == null)
            {
                obstacleDetector = GetComponent<DynamicObstacleDetector>();
                if (obstacleDetector == null)
                    obstacleDetector = gameObject.AddComponent<DynamicObstacleDetector>();
            }
        }

        private void OnEnable()
        {
            if (obstacleDetector != null)
            {
                obstacleDetector.OnObstaclesChanged += HandleObstaclesChanged;
                obstacleDetector.OnObstacleDetected += HandleObstacleDetected;
                obstacleDetector.OnObstacleUpdated += HandleObstacleUpdated;
            }
        }

        private void OnDisable()
        {
            if (obstacleDetector != null)
            {
                obstacleDetector.OnObstaclesChanged -= HandleObstaclesChanged;
                obstacleDetector.OnObstacleDetected -= HandleObstacleDetected;
                obstacleDetector.OnObstacleUpdated -= HandleObstacleUpdated;
            }
        }

        public void Setup(MapLoader loader, PathRenderer renderer, AStarPathfinder finder)
        {
            mapLoader = loader;
            pathRenderer = renderer;
            pathfinder = finder;
            isInitialized = true;
        }

        private void Update()
        {
            if (!autoReplanning || !isReplanning || currentPath == null)
                return;

            if (Time.time - lastReplanningTime < replanningCooldown)
                return;

            CheckAndReplanning();
        }

        public void SetPathfinder(AStarPathfinder finder)
        {
            pathfinder = finder;
        }

        public void SetCurrentPath(List<Vector3> path, Vector3 start, Vector3 end)
        {
            currentPath = path;
            currentStart = start;
            currentEnd = end;
            isReplanning = path != null && path.Count > 0;
        }

        public void ClearCurrentPath()
        {
            currentPath = null;
            isReplanning = false;
        }

        private void HandleObstaclesChanged(List<DynamicObstacle> obstacles)
        {
            OnObstacleCountChanged?.Invoke(obstacles.Count);

            if (autoReplanning && isReplanning)
            {
                CheckAndReplanning();
            }
        }

        private void HandleObstacleDetected(DynamicObstacle obstacle)
        {
            if (pathfinder != null)
            {
                pathfinder.SetDynamicObstacle(obstacle.Id, obstacle.Position, obstacle.Radius + obstacleDetector.obstacleBuffer);
            }
        }

        private void HandleObstacleUpdated(DynamicObstacle obstacle)
        {
            if (pathfinder != null)
            {
                pathfinder.UpdateDynamicObstacle(obstacle.Id, obstacle.Position, obstacle.Radius + obstacleDetector.obstacleBuffer);
            }
        }

        private void CheckAndReplanning()
        {
            if (obstacleDetector == null || obstacleDetector.ActiveObstacles.Count == 0)
                return;

            bool isPathBlocked = obstacleDetector.HasObstacleNearPath(currentPath, pathBlockThreshold);

            if (isPathBlocked)
            {
                ReplanningPath();
            }
        }

        public void ReplanningPath()
        {
            if (!isInitialized || pathfinder == null || mapLoader == null)
            {
                Debug.LogWarning("[DynamicObstacleManager] Not properly initialized");
                return;
            }

            lastReplanningTime = Time.time;

            UpdatePathfinderObstacles();

            List<Vector3> newPath = pathfinder.FindPath(currentStart, currentEnd);

            if (newPath != null && newPath.Count > 0)
            {
                newPath = pathfinder.SmoothPath(newPath, 5, 0.3f);

                currentPath = newPath;

                if (pathRenderer != null)
                {
                    pathRenderer.DrawPath(newPath);
                }

                OnPathReplanned?.Invoke(newPath);

                Debug.Log($"[DynamicObstacleManager] Path replanned. New path has {newPath.Count} points");
            }
            else
            {
                Debug.LogWarning("[DynamicObstacleManager] Failed to replan path. Obstacles may completely block route.");
            }
        }

        private void UpdatePathfinderObstacles()
        {
            if (pathfinder == null || obstacleDetector == null)
                return;

            pathfinder.ClearAllDynamicObstacles();

            foreach (var obstacle in obstacleDetector.ActiveObstacles.Values)
            {
                Vector3 obstaclePos = obstacle.Position;

                if (obstacleDetector.enablePrediction && obstacle.Velocity.magnitude > 0.1f)
                {
                    obstaclePos = obstacle.PredictedPosition;
                }

                pathfinder.SetDynamicObstacle(
                    obstacle.Id,
                    obstaclePos,
                    obstacle.Radius + obstacleDetector.obstacleBuffer
                );
            }
        }

        public DynamicObstacle AddObstacle(Vector3 position, float radius)
        {
            if (obstacleDetector == null) return null;
            return obstacleDetector.AddObstacle(position, radius);
        }

        public void RemoveObstacle(int id)
        {
            obstacleDetector?.RemoveObstacle(id);
            pathfinder?.ClearDynamicObstacle(id);
        }

        public void ClearAllObstacles()
        {
            obstacleDetector?.ClearAllObstacles();
            pathfinder?.ClearAllDynamicObstacles();
        }

        public void SetDetectionEnabled(bool enabled)
        {
            obstacleDetector?.SetDetectionEnabled(enabled);
        }

        public DynamicObstacle ReportObstacleFromRaycast(Vector3 hitPosition, Vector3 hitNormal, float confidence = 0.8f)
        {
            return obstacleDetector?.ReportObstacleFromRaycast(hitPosition, hitNormal, confidence);
        }

        public DynamicObstacle ReportObstacleFromBoundingBox(Vector3 center, Vector3 size, float confidence = 0.9f)
        {
            return obstacleDetector?.ReportObstacleFromBoundingBox(center, size, confidence);
        }

        public void ProcessARFrame(List<Vector3> detectedPoints, float confidenceThreshold = 0.5f)
        {
            obstacleDetector?.ProcessARFrame(detectedPoints, confidenceThreshold);
        }

        private void OnGUI()
        {
            if (!showDebugInfo) return;

            GUILayout.BeginArea(new Rect(Screen.width - 220, 170, 210, 120));
            GUILayout.Label("[Dynamic Obstacle Manager]", GUILayout.Width(200));
            GUILayout.Label($"Active Obstacles: {ActiveObstacleCount}", GUILayout.Width(200));
            GUILayout.Label($"Auto Replanning: {autoReplanning}", GUILayout.Width(200));
            GUILayout.Label($"Is Replanning: {isReplanning}", GUILayout.Width(200));

            if (isReplanning && GUILayout.Button("Force Replanning", GUILayout.Width(150)))
            {
                ReplanningPath();
            }

            GUILayout.EndArea();
        }
    }
}
