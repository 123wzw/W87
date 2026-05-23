using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARIndoorNavigation
{
    [RequireComponent(typeof(ARRaycastManager))]
    [RequireComponent(typeof(ARPlaneManager))]
    [RequireComponent(typeof(ARAnchorManager))]
    public class ARPlaneDetector : MonoBehaviour
    {
        public event Action<Vector3, Pose> OnPlaneSelected;
        public event Action<List<ARPlane>> OnPlanesChanged;
        public event Action<bool> OnDetectionStateChanged;

        [Header("Plane Detection")]
        public bool enablePlaneDetection = true;
        public PlaneDetectionMode detectionMode = PlaneDetectionMode.Horizontal;
        public float minPlaneArea = 0.1f;
        public int maxPlanes = 10;

        [Header("Visualization")]
        public bool showPlaneVisualization = true;
        public Color planeColor = new Color(0.8f, 0.9f, 1f, 0.3f);
        public GameObject planePrefab;

        [Header("Selection")]
        public bool allowSelection = true;
        public float selectionCooldown = 0.5f;
        public LayerMask selectionLayer = ~0;

        private ARRaycastManager raycastManager;
        private ARPlaneManager planeManager;
        private ARAnchorManager anchorManager;
        private List<ARPlane> detectedPlanes = new List<ARPlane>();
        private float lastSelectionTime;
        private bool isInitialized;

        public ARPlaneManager PlaneManager => planeManager;
        public List<ARPlane> DetectedPlanes => detectedPlanes;
        public bool IsDetectionActive => enablePlaneDetection && isInitialized;

        private void Awake()
        {
            InitializeComponents();
        }

        private void InitializeComponents()
        {
            if (isInitialized) return;

            raycastManager = GetComponent<ARRaycastManager>();
            planeManager = GetComponent<ARPlaneManager>();
            anchorManager = GetComponent<ARAnchorManager>();

            if (raycastManager == null)
                raycastManager = gameObject.AddComponent<ARRaycastManager>();

            if (planeManager == null)
                planeManager = gameObject.AddComponent<ARPlaneManager>();

            if (anchorManager == null)
                anchorManager = gameObject.AddComponent<ARAnchorManager>();

            isInitialized = true;
        }

        private void OnEnable()
        {
            if (planeManager != null)
            {
                planeManager.planesChanged += OnPlanesChangedHandler;
            }
        }

        private void OnDisable()
        {
            if (planeManager != null)
            {
                planeManager.planesChanged -= OnPlanesChangedHandler;
            }
        }

        private void Update()
        {
            if (!enablePlaneDetection || !allowSelection)
                return;

            HandleTouchInput();
        }

        private void HandleTouchInput()
        {
            if (Input.touchCount == 0)
                return;

            Touch touch = Input.GetTouch(0);

            if (touch.phase != TouchPhase.Began)
                return;

            if (Time.time - lastSelectionTime < selectionCooldown)
                return;

            if (TrySelectPlane(touch.position, out Vector3 hitPosition, out Pose hitPose))
            {
                lastSelectionTime = Time.time;
                OnPlaneSelected?.Invoke(hitPosition, hitPose);
            }
        }

        private bool TrySelectPlane(Vector2 screenPosition, out Vector3 worldPosition, out Pose pose)
        {
            worldPosition = Vector3.zero;
            pose = default;

            if (raycastManager == null)
                return false;

            List<ARRaycastHit> hits = new List<ARRaycastHit>();

            if (raycastManager.Raycast(screenPosition, hits, TrackableType.PlaneWithinPolygon))
            {
                var hit = hits[0];
                worldPosition = hit.pose.position;
                pose = hit.pose;

                return true;
            }

            return false;
        }

        private void OnPlanesChangedHandler(ARPlanesChangedEventArgs args)
        {
            foreach (var addedPlane in args.added)
            {
                if (detectedPlanes.Count >= maxPlanes)
                {
                    planeManager.subsystem?.Stop();
                    break;
                }

                if (addedPlane.size.x * addedPlane.size.y >= minPlaneArea)
                {
                    detectedPlanes.Add(addedPlane);
                    ConfigurePlaneVisualization(addedPlane);
                }
            }

            foreach (var updatedPlane in args.updated)
            {
                if (!detectedPlanes.Contains(updatedPlane))
                {
                    if (updatedPlane.size.x * updatedPlane.size.y >= minPlaneArea &&
                        detectedPlanes.Count < maxPlanes)
                    {
                        detectedPlanes.Add(updatedPlane);
                    }
                }
            }

            foreach (var removedPlane in args.removed)
            {
                detectedPlanes.Remove(removedPlane);
            }

            OnPlanesChanged?.Invoke(detectedPlanes);
        }

        private void ConfigurePlaneVisualization(ARPlane plane)
        {
            if (!showPlaneVisualization)
            {
                if (plane.gameObject.GetComponent<ARPlaneMeshVisualizer>() != null)
                    plane.gameObject.GetComponent<ARPlaneMeshVisualizer>().enabled = false;
                return;
            }

            ARPlaneMeshVisualizer visualizer = plane.gameObject.GetComponent<ARPlaneMeshVisualizer>();
            if (visualizer == null)
                visualizer = plane.gameObject.AddComponent<ARPlaneMeshVisualizer>();

            Renderer renderer = plane.gameObject.GetComponent<Renderer>();
            if (renderer != null)
            {
                Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.color = planeColor;
                mat.SetFloat("_Smoothness", 0.2f);
                renderer.material = mat;
            }
        }

        public void SetPlaneDetectionEnabled(bool enabled)
        {
            enablePlaneDetection = enabled;

            if (planeManager != null)
            {
                if (enabled)
                {
                    planeManager.subsystem?.Start();
                    SetAllPlanesActive(true);
                }
                else
                {
                    planeManager.subsystem?.Stop();
                    SetAllPlanesActive(false);
                }
            }

            OnDetectionStateChanged?.Invoke(enabled);
        }

        public void SetDetectionMode(PlaneDetectionMode mode)
        {
            detectionMode = mode;

            if (planeManager != null)
            {
                planeManager.requestedDetectionMode = mode;
            }
        }

        private void SetAllPlanesActive(bool active)
        {
            foreach (var plane in detectedPlanes)
            {
                if (plane != null && plane.gameObject != null)
                {
                    plane.gameObject.SetActive(active);
                }
            }
        }

        public ARPlane GetNearestPlane(Vector3 position)
        {
            ARPlane nearest = null;
            float minDist = float.MaxValue;

            foreach (var plane in detectedPlanes)
            {
                if (plane == null) continue;

                float dist = Vector3.Distance(position, plane.transform.position);
                if (dist < minDist)
                {
                    minDist = dist;
                    nearest = plane;
                }
            }

            return nearest;
        }

        public Pose? GetPlanePose(Vector3 position)
        {
            ARPlane plane = GetNearestPlane(position);
            if (plane == null) return null;

            return new Pose(plane.transform.position, plane.transform.rotation);
        }

        public ARAnchor CreateAnchorAtPosition(Vector3 position, Quaternion rotation)
        {
            if (anchorManager == null) return null;

            GameObject anchorObject = new GameObject("ARAnchor");
            anchorObject.transform.position = position;
            anchorObject.transform.rotation = rotation;

            ARAnchor anchor = anchorObject.AddComponent<ARAnchor>();

            return anchor;
        }

        public void ClearDetectedPlanes()
        {
            foreach (var plane in detectedPlanes)
            {
                if (plane != null && plane.gameObject != null)
                {
                    Destroy(plane.gameObject);
                }
            }

            detectedPlanes.Clear();
        }

        public float GetAveragePlaneHeight()
        {
            if (detectedPlanes.Count == 0)
                return 0f;

            float sum = 0f;
            int count = 0;

            foreach (var plane in detectedPlanes)
            {
                if (plane != null)
                {
                    sum += plane.transform.position.y;
                    count++;
                }
            }

            return count > 0 ? sum / count : 0f;
        }
    }
}
