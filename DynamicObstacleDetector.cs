using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class DynamicObstacle
    {
        public int Id;
        public Vector3 Position;
        public float Radius;
        public float Confidence;
        public float LastUpdateTime;
        public bool IsActive;
        public Vector3 Velocity;
        public Vector3 PredictedPosition;

        public DynamicObstacle(int id, Vector3 position, float radius)
        {
            Id = id;
            Position = position;
            Radius = radius;
            Confidence = 1f;
            LastUpdateTime = Time.time;
            IsActive = true;
            Velocity = Vector3.zero;
            PredictedPosition = position;
        }
    }

    public class DynamicObstacleDetector : MonoBehaviour
    {
        [Header("Detection Settings")]
        [Tooltip("Enable dynamic obstacle detection")]
        public bool enableDetection = true;

        [Tooltip("Detection interval in seconds")]
        public float detectionInterval = 0.2f;

        [Tooltip("Time before obstacle expires if not updated")]
        public float obstacleExpiryTime = 1f;

        [Tooltip("Minimum confidence to keep obstacle")]
        public float minConfidence = 0.3f;

        [Tooltip("Obstacle growth rate based on confidence")]
        public float obstacleGrowthRate = 0.1f;

        [Header("AR Integration")]
        [Tooltip("Enable AR camera frame processing for obstacle detection")]
        public bool enableARFrameProcessing = true;

        [Tooltip("AR raycast hit distance threshold for obstacle detection")]
        public float arHitDistanceThreshold = 0.5f;

        [Tooltip("Minimum obstacle size to consider")]
        public float minObstacleSize = 0.1f;

        [Header("Obstacle Parameters")]
        [Tooltip("Default obstacle radius in meters")]
        public float defaultObstacleRadius = 0.2f;

        [Tooltip("Maximum obstacle radius")]
        public float maxObstacleRadius = 0.5f;

        [Tooltip("Obstacle buffer radius for path planning")]
        public float obstacleBuffer = 0.1f;

        [Header("Prediction Settings")]
        [Tooltip("Enable velocity-based prediction")]
        public bool enablePrediction = true;

        [Tooltip("Prediction time in seconds")]
        public float predictionTime = 0.5f;

        [Header("Debug")]
        public bool showDebugVisualization = true;
        public Color obstacleColor = new Color(1f, 0f, 0f, 0.5f);
        public Color predictedColor = new Color(1f, 0.5f, 0f, 0.3f);

        private Dictionary<int, DynamicObstacle> activeObstacles = new Dictionary<int, DynamicObstacle>();
        private List<DynamicObstacle> expiredObstacles = new List<DynamicObstacle>();
        private float lastDetectionTime;
        private int nextObstacleId = 1;

        public event Action<DynamicObstacle> OnObstacleDetected;
        public event Action<DynamicObstacle> OnObstacleUpdated;
        public event Action<DynamicObstacle> OnObstacleExpired;
        public event Action<List<DynamicObstacle>> OnObstaclesChanged;

        public Dictionary<int, DynamicObstacle> ActiveObstacles => activeObstacles;

        private void Update()
        {
            if (!enableDetection) return;

            UpdateObstacles();
            RemoveExpiredObstacles();
        }

        public DynamicObstacle AddObstacle(Vector3 position, float radius)
        {
            DynamicObstacle obstacle = new DynamicObstacle(nextObstacleId++, position, radius);
            activeObstacles[obstacle.Id] = obstacle;

            OnObstacleDetected?.Invoke(obstacle);
            OnObstaclesChanged?.Invoke(GetActiveObstacleList());

            return obstacle;
        }

        public void UpdateObstacle(int id, Vector3 newPosition)
        {
            if (activeObstacles.TryGetValue(id, out DynamicObstacle obstacle))
            {
                Vector3 oldPosition = obstacle.Position;
                obstacle.Velocity = (newPosition - oldPosition) / Mathf.Max(Time.deltaTime, 0.001f);
                obstacle.Position = newPosition;
                obstacle.LastUpdateTime = Time.time;
                obstacle.Confidence = Mathf.Min(1f, obstacle.Confidence + Time.deltaTime * 2f);

                if (enablePrediction)
                {
                    obstacle.PredictedPosition = newPosition + obstacle.Velocity * predictionTime;
                }

                OnObstacleUpdated?.Invoke(obstacle);
            }
        }

        public void RemoveObstacle(int id)
        {
            if (activeObstacles.TryGetValue(id, out DynamicObstacle obstacle))
            {
                obstacle.IsActive = false;
                activeObstacles.Remove(id);
                expiredObstacles.Add(obstacle);

                OnObstacleExpired?.Invoke(obstacle);
                OnObstaclesChanged?.Invoke(GetActiveObstacleList());
            }
        }

        private void UpdateObstacles()
        {
            if (Time.time - lastDetectionTime < detectionInterval) return;

            lastDetectionTime = Time.time;

            foreach (var obstacle in new List<DynamicObstacle>(activeObstacles.Values))
            {
                if (enablePrediction)
                {
                    obstacle.PredictedPosition = obstacle.Position + obstacle.Velocity * predictionTime;
                }

                obstacle.Confidence = Mathf.Max(0f, obstacle.Confidence - Time.deltaTime * obstacleGrowthRate);
            }

            OnObstaclesChanged?.Invoke(GetActiveObstacleList());
        }

        private void RemoveExpiredObstacles()
        {
            bool hasChanges = false;

            foreach (var obstacle in new List<DynamicObstacle>(activeObstacles.Values))
            {
                float timeSinceUpdate = Time.time - obstacle.LastUpdateTime;

                if (timeSinceUpdate > obstacleExpiryTime || obstacle.Confidence < minConfidence)
                {
                    RemoveObstacle(obstacle.Id);
                    hasChanges = true;
                }
            }

            if (hasChanges)
            {
                OnObstaclesChanged?.Invoke(GetActiveObstacleList());
            }
        }

        public List<DynamicObstacle> GetActiveObstacleList()
        {
            return new List<DynamicObstacle>(activeObstacles.Values);
        }

        public List<Vector3> GetObstaclePositions()
        {
            List<Vector3> positions = new List<Vector3>();

            foreach (var obstacle in activeObstacles.Values)
            {
                positions.Add(obstacle.Position);

                if (enablePrediction && obstacle.Velocity.magnitude > 0.1f)
                {
                    positions.Add(obstacle.PredictedPosition);
                }
            }

            return positions;
        }

        public List<float> GetObstacleRadii()
        {
            List<float> radii = new List<float>();

            foreach (var obstacle in activeObstacles.Values)
            {
                float radius = Mathf.Min(
                    obstacle.Radius + obstacleBuffer,
                    maxObstacleRadius
                );

                radii.Add(radius);

                if (enablePrediction && obstacle.Velocity.magnitude > 0.1f)
                {
                    radii.Add(radius * 0.8f);
                }
            }

            return radii;
        }

        public bool HasObstacleNearPath(List<Vector3> pathPoints, float threshold = 0.3f)
        {
            if (pathPoints == null || pathPoints.Count < 2) return false;

            foreach (var obstacle in activeObstacles.Values)
            {
                for (int i = 0; i < pathPoints.Count - 1; i++)
                {
                    float distance = DistancePointToSegment(
                        obstacle.Position,
                        pathPoints[i],
                        pathPoints[i + 1]
                    );

                    float effectiveRadius = obstacle.Radius + obstacleBuffer + threshold;

                    if (distance < effectiveRadius)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private float DistancePointToSegment(Vector3 point, Vector3 segmentStart, Vector3 segmentEnd)
        {
            Vector3 segment = segmentEnd - segmentStart;
            float segmentLength = segment.magnitude;

            if (segmentLength < 0.0001f)
                return Vector3.Distance(point, segmentStart);

            float t = Mathf.Max(0, Mathf.Min(1, Vector3.Dot(point - segmentStart, segment) / (segmentLength * segmentLength)));
            Vector3 projection = segmentStart + t * segment;

            return Vector3.Distance(point, projection);
        }

        public void ProcessARFrame(List<Vector3> detectedPoints, float confidenceThreshold = 0.5f)
        {
            if (!enableDetection || !enableARFrameProcessing || detectedPoints == null)
                return;

            List<DynamicObstacle> existingObstacles = GetActiveObstacleList();

            foreach (var point in detectedPoints)
            {
                bool matchedExisting = false;

                foreach (var obstacle in existingObstacles)
                {
                    float distance = Vector3.Distance(point, obstacle.Position);
                    float matchRadius = obstacle.Radius + obstacleBuffer;

                    if (distance < matchRadius)
                    {
                        UpdateObstacle(obstacle.Id, point);
                        matchedExisting = true;
                        break;
                    }
                }

                if (!matchedExisting)
                {
                    AddObstacle(point, defaultObstacleRadius);
                }
            }
        }

        public DynamicObstacle ReportObstacleFromRaycast(Vector3 hitPosition, Vector3 hitNormal, float confidence = 0.8f)
        {
            if (!enableDetection) return null;

            float obstacleRadius = Mathf.Max(minObstacleSize, defaultObstacleRadius);

            DynamicObstacle existingObstacle = FindNearestObstacle(hitPosition, obstacleRadius);

            if (existingObstacle != null)
            {
                UpdateObstacle(existingObstacle.Id, hitPosition);
                existingObstacle.Confidence = Mathf.Min(1f, confidence);
                return existingObstacle;
            }

            DynamicObstacle newObstacle = AddObstacle(hitPosition, obstacleRadius);
            newObstacle.Confidence = confidence;
            return newObstacle;
        }

        public DynamicObstacle ReportObstacleFromBoundingBox(Vector3 center, Vector3 size, float confidence = 0.9f)
        {
            if (!enableDetection) return null;

            float obstacleRadius = Mathf.Max(size.x, size.z) / 2f;
            obstacleRadius = Mathf.Clamp(obstacleRadius, minObstacleSize, maxObstacleRadius);

            DynamicObstacle existingObstacle = FindNearestObstacle(center, obstacleRadius);

            if (existingObstacle != null)
            {
                UpdateObstacle(existingObstacle.Id, center);
                existingObstacle.Radius = obstacleRadius;
                existingObstacle.Confidence = Mathf.Min(1f, confidence);
                return existingObstacle;
            }

            DynamicObstacle newObstacle = AddObstacle(center, obstacleRadius);
            newObstacle.Confidence = confidence;
            return newObstacle;
        }

        private DynamicObstacle FindNearestObstacle(Vector3 position, float maxDistance)
        {
            DynamicObstacle nearest = null;
            float nearestDistance = float.MaxValue;

            foreach (var obstacle in activeObstacles.Values)
            {
                float distance = Vector3.Distance(position, obstacle.Position);
                if (distance < maxDistance && distance < nearestDistance)
                {
                    nearest = obstacle;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        public List<DynamicObstacle> GetObstaclesNearPosition(Vector3 position, float radius)
        {
            List<DynamicObstacle> nearbyObstacles = new List<DynamicObstacle>();

            foreach (var obstacle in activeObstacles.Values)
            {
                float distance = Vector3.Distance(position, obstacle.Position);
                if (distance < radius + obstacle.Radius)
                {
                    nearbyObstacles.Add(obstacle);
                }
            }

            return nearbyObstacles;
        }

        public void SetDetectionEnabled(bool enabled)
        {
            enableDetection = enabled;

            if (!enabled)
            {
                ClearAllObstacles();
            }
        }

        public void ClearAllObstacles()
        {
            foreach (var obstacle in activeObstacles.Values)
            {
                obstacle.IsActive = false;
                expiredObstacles.Add(obstacle);
                OnObstacleExpired?.Invoke(obstacle);
            }

            activeObstacles.Clear();
            OnObstaclesChanged?.Invoke(new List<DynamicObstacle>());
        }

        private void OnDrawGizmos()
        {
            if (!showDebugVisualization) return;

            foreach (var obstacle in activeObstacles.Values)
            {
                Gizmos.color = obstacleColor;
                Gizmos.DrawWireSphere(obstacle.Position, obstacle.Radius + obstacleBuffer);

                if (enablePrediction && obstacle.Velocity.magnitude > 0.1f)
                {
                    Gizmos.color = predictedColor;
                    Gizmos.DrawLine(obstacle.Position, obstacle.PredictedPosition);
                    Gizmos.DrawWireSphere(obstacle.PredictedPosition, obstacle.Radius * 0.8f);
                }
            }
        }
    }
}
