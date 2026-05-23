using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARIndoorNavigation
{
    [RequireComponent(typeof(ARRaycastManager))]
    public class GroundCalibrator : MonoBehaviour
    {
        [Header("Calibration Settings")]
        [Tooltip("How often to perform ground raycast (seconds)")]
        public float calibrationInterval = 0.1f;

        [Tooltip("Number of samples for height smoothing")]
        public int smoothingSamples = 5;

        [Tooltip("Maximum allowed height change per update (meters)")]
        public float maxHeightChange = 0.05f;

        [Tooltip("Height offset above detected ground")]
        public float heightOffset = 0.01f;

        [Tooltip("Enable continuous calibration")]
        public bool enableContinuousCalibration = true;

        [Header("Raycast Settings")]
        [Tooltip("Screen position for raycast (normalized 0-1)")]
        public Vector2 screenPosition = new Vector2(0.5f, 0.5f);

        [Tooltip("Maximum raycast distance")]
        public float maxRaycastDistance = 10f;

        [Header("Debug")]
        public bool showDebugInfo = false;

        private ARRaycastManager raycastManager;
        private Camera arCamera;

        private float currentGroundHeight = 0f;
        private float targetGroundHeight = 0f;
        private Queue<float> heightSamples = new Queue<float>();
        private float lastCalibrationTime;
        private bool isCalibrated = false;
        private Vector3 lastGroundNormal = Vector3.up;

        private ARAnchor groundAnchor;
        private GameObject anchorObject;

        public float CurrentGroundHeight => currentGroundHeight;
        public float TargetGroundHeight => targetGroundHeight;
        public bool IsCalibrated => isCalibrated;
        public Vector3 GroundNormal => lastGroundNormal;

        public event Action<float> OnGroundHeightUpdated;
        public event Action<bool> OnCalibrationStateChanged;

        private void Awake()
        {
            InitializeComponents();
        }

        private void InitializeComponents()
        {
            raycastManager = GetComponent<ARRaycastManager>();
            if (raycastManager == null)
                raycastManager = gameObject.AddComponent<ARRaycastManager>();

            arCamera = GetComponentInChildren<Camera>();
            if (arCamera == null)
                arCamera = Camera.main;
        }

        private void OnEnable()
        {
            if (enableContinuousCalibration)
            {
                StartCalibration();
            }
        }

        private void OnDisable()
        {
            StopCalibration();
        }

        private void Update()
        {
            if (!enableContinuousCalibration) return;
            if (Time.time - lastCalibrationTime < calibrationInterval) return;

            PerformGroundDetection();
            lastCalibrationTime = Time.time;
        }

        public void StartCalibration()
        {
            enableContinuousCalibration = true;
            lastCalibrationTime = Time.time;
            OnCalibrationStateChanged?.Invoke(true);

            PerformGroundDetection();
        }

        public void StopCalibration()
        {
            enableContinuousCalibration = false;
            OnCalibrationStateChanged?.Invoke(false);
        }

        public bool PerformGroundDetection()
        {
            if (raycastManager == null) return false;

            Vector2 screenPos = GetScreenPosition();
            List<ARRaycastHit> hits = new List<ARRaycastHit>();

            if (raycastManager.Raycast(screenPos, hits, TrackableType.PlaneWithinPolygon))
            {
                ARRaycastHit bestHit = FindBestHit(hits);

                if (bestHit.trackable is ARPlane plane)
                {
                    UpdateGroundHeight(bestHit.pose.position.y);
                    lastGroundNormal = plane.normal;

                    if (groundAnchor == null)
                    {
                        CreateGroundAnchor(bestHit.pose);
                    }
                    else
                    {
                        UpdateGroundAnchor(bestHit.pose);
                    }

                    if (!isCalibrated)
                    {
                        isCalibrated = true;
                        currentGroundHeight = bestHit.pose.position.y;
                        targetGroundHeight = bestHit.pose.position.y;
                    }

                    return true;
                }
            }

            return false;
        }

        private Vector2 GetScreenPosition()
        {
            if (arCamera != null)
            {
                return new Vector2(
                    arCamera.pixelWidth * screenPosition.x,
                    arCamera.pixelHeight * screenPosition.y
                );
            }

            return new Vector2(Screen.width * screenPosition.x, Screen.height * screenPosition.y);
        }

        private ARRaycastHit FindBestHit(List<ARRaycastHit> hits)
        {
            ARRaycastHit bestHit = hits[0];
            float bestDistance = float.MaxValue;

            foreach (var hit in hits)
            {
                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    bestHit = hit;
                }
            }

            return bestHit;
        }

        private void UpdateGroundHeight(float detectedHeight)
        {
            heightSamples.Enqueue(detectedHeight);

            if (heightSamples.Count > smoothingSamples)
            {
                heightSamples.Dequeue();
            }

            float smoothedHeight = CalculateSmoothedHeight();

            float heightDiff = smoothedHeight - currentGroundHeight;
            if (Mathf.Abs(heightDiff) > maxHeightChange)
            {
                smoothedHeight = currentGroundHeight + Mathf.Sign(heightDiff) * maxHeightChange;
            }

            targetGroundHeight = smoothedHeight;
            currentGroundHeight = Mathf.Lerp(currentGroundHeight, targetGroundHeight, Time.deltaTime * 5f);

            OnGroundHeightUpdated?.Invoke(currentGroundHeight + heightOffset);
        }

        private float CalculateSmoothedHeight()
        {
            if (heightSamples.Count == 0) return currentGroundHeight;

            float sum = 0f;
            foreach (float sample in heightSamples)
            {
                sum += sample;
            }

            return sum / heightSamples.Count;
        }

        private void CreateGroundAnchor(Pose pose)
        {
            anchorObject = new GameObject("GroundAnchor");
            anchorObject.transform.position = pose.position;
            anchorObject.transform.rotation = pose.rotation;

            groundAnchor = anchorObject.AddComponent<ARAnchor>();
        }

        private void UpdateGroundAnchor(Pose pose)
        {
            if (anchorObject == null) return;

            anchorObject.transform.position = Vector3.Lerp(
                anchorObject.transform.position,
                pose.position,
                Time.deltaTime * 3f
            );

            anchorObject.transform.rotation = Quaternion.Lerp(
                anchorObject.transform.rotation,
                pose.rotation,
                Time.deltaTime * 3f
            );
        }

        public float GetAdjustedHeight(float baseHeight)
        {
            return currentGroundHeight + heightOffset;
        }

        public Vector3 GetAdjustedPosition(Vector3 position)
        {
            return new Vector3(position.x, currentGroundHeight + heightOffset, position.z);
        }

        public void ResetCalibration()
        {
            heightSamples.Clear();
            isCalibrated = false;
            currentGroundHeight = 0f;
            targetGroundHeight = 0f;

            if (anchorObject != null)
            {
                Destroy(anchorObject);
                anchorObject = null;
            }
            groundAnchor = null;
        }

        public void ForceCalibration(float height)
        {
            currentGroundHeight = height;
            targetGroundHeight = height;
            isCalibrated = true;

            OnGroundHeightUpdated?.Invoke(currentGroundHeight + heightOffset);
        }

        private void OnGUI()
        {
            if (!showDebugInfo) return;

            GUILayout.BeginArea(new Rect(Screen.width - 220, 10, 210, 150));
            GUILayout.Label("[Ground Calibrator]", GUILayout.Width(200));
            GUILayout.Label($"Calibrated: {isCalibrated}", GUILayout.Width(200));
            GUILayout.Label($"Current Height: {currentGroundHeight:F4}", GUILayout.Width(200));
            GUILayout.Label($"Target Height: {targetGroundHeight:F4}", GUILayout.Width(200));
            GUILayout.Label($"Samples: {heightSamples.Count}/{smoothingSamples}", GUILayout.Width(200));
            GUILayout.Label($"Ground Normal: {lastGroundNormal}", GUILayout.Width(200));
            GUILayout.EndArea();
        }
    }
}
