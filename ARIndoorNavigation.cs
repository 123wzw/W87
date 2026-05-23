using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace ARIndoorNavigation
{
    public class ARIndoorNavigation : MonoBehaviour
    {
        public enum NavigationState
        {
            Idle,
            DetectingPlane,
            MapLoading,
            Ready,
            Navigating
        }

        [Header("Components")]
        public ARPlaneDetector planeDetector;
        public MapLoader mapLoader;
        public PathRenderer pathRenderer;
        public GroundCalibrator groundCalibrator;
        public DynamicObstacleManager obstacleManager;
        public Transform arSessionOrigin;

        [Header("Map Settings")]
        public string mapResourcePath = "Maps/floorplan";
        public float mapScale = 1f;
        public float mapHeightOffset = 0.01f;

        [Header("Navigation Settings")]
        public bool autoSelectDestination = false;
        public string defaultDestination = "";
        public float userHeight = 1.6f;

        [Header("Ground Calibration")]
        [Tooltip("Enable continuous ground tracking for path")]
        public bool enableGroundTracking = true;

        [Tooltip("Minimum height difference to trigger path adjustment")]
        public float heightAdjustmentThreshold = 0.005f;

        [Tooltip("Delay before applying height changes")]
        public float heightAdjustmentDelay = 0.1f;

        [Header("Dynamic Obstacle Avoidance")]
        [Tooltip("Enable dynamic obstacle avoidance")]
        public bool enableDynamicAvoidance = true;

        [Header("UI")]
        public bool showDebugUI = true;

        private NavigationState currentState = NavigationState.Idle;
        private Vector3? currentPosition;
        private Vector3? selectedDestination;
        private bool isMapPlaced = false;
        private float lastGroundHeight = 0f;
        private float lastHeightAdjustmentTime = 0f;

        public NavigationState CurrentState => currentState;
        public bool IsMapLoaded => mapLoader.CurrentMap != null;
        public bool IsMapPlaced => isMapPlaced;
        public float CurrentGroundHeight => groundCalibrator != null ? groundCalibrator.CurrentGroundHeight : 0f;
        public int ActiveObstacleCount => obstacleManager != null ? obstacleManager.ActiveObstacleCount : 0;

        public event Action<NavigationState> OnStateChanged;
        public event Action<bool> OnNavigationStarted;
        public event Action OnNavigationEnded;
        public event Action<float> OnGroundHeightUpdated;

        private void Awake()
        {
            InitializeComponents();
        }

        private void InitializeComponents()
        {
            if (planeDetector == null)
                planeDetector = GetComponent<ARPlaneDetector>() ?? gameObject.AddComponent<ARPlaneDetector>();

            if (mapLoader == null)
                mapLoader = GetComponent<MapLoader>() ?? gameObject.AddComponent<MapLoader>();

            if (pathRenderer == null)
            {
                GameObject pathRendererObj = new GameObject("PathRenderer");
                pathRendererObj.transform.SetParent(transform, false);
                pathRenderer = pathRendererObj.AddComponent<PathRenderer>();
            }

            if (groundCalibrator == null)
                groundCalibrator = GetComponent<GroundCalibrator>() ?? gameObject.AddComponent<GroundCalibrator>();

            if (obstacleManager == null)
                obstacleManager = GetComponent<DynamicObstacleManager>() ?? gameObject.AddComponent<DynamicObstacleManager>();

            if (arSessionOrigin == null)
                arSessionOrigin = transform;

            pathRenderer.enableGroundFollowing = enableGroundTracking;
        }

        private void OnEnable()
        {
            if (planeDetector != null)
            {
                planeDetector.OnPlaneSelected += HandlePlaneSelected;
            }

            if (mapLoader != null)
            {
                mapLoader.OnMapLoaded += HandleMapLoaded;
                mapLoader.OnMapLoadFailed += HandleMapLoadFailed;
            }

            if (groundCalibrator != null)
            {
                groundCalibrator.OnGroundHeightUpdated += HandleGroundHeightUpdated;
            }

            if (obstacleManager != null)
            {
                obstacleManager.OnPathReplanned += HandlePathReplanned;
            }
        }

        private void OnDisable()
        {
            if (planeDetector != null)
            {
                planeDetector.OnPlaneSelected -= HandlePlaneSelected;
            }

            if (mapLoader != null)
            {
                mapLoader.OnMapLoaded -= HandleMapLoaded;
                mapLoader.OnMapLoadFailed -= HandleMapLoadFailed;
            }

            if (groundCalibrator != null)
            {
                groundCalibrator.OnGroundHeightUpdated -= HandleGroundHeightUpdated;
            }

            if (obstacleManager != null)
            {
                obstacleManager.OnPathReplanned -= HandlePathReplanned;
            }
        }

        private void Update()
        {
            HandleInput();
            UpdateUserPosition();
        }

        private void HandleInput()
        {
            if (Input.GetKeyDown(KeyCode.L))
            {
                StartPlaneDetection();
            }

            if (Input.GetKeyDown(KeyCode.M))
            {
                LoadMap();
            }

            if (Input.GetKeyDown(KeyCode.N))
            {
                StartNavigation();
            }

            if (Input.GetKeyDown(KeyCode.C))
            {
                ClearNavigation();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                ResetAll();
            }

            if (Input.GetKeyDown(KeyCode.G))
            {
                ToggleGroundTracking();
            }

            if (Input.GetKeyDown(KeyCode.O))
            {
                ToggleDynamicAvoidance();
            }
        }

        public void StartPlaneDetection()
        {
            SetState(NavigationState.DetectingPlane);
            planeDetector.SetPlaneDetectionEnabled(true);
            planeDetector.SetDetectionMode(PlaneDetectionMode.Horizontal);

            if (groundCalibrator != null)
            {
                groundCalibrator.StartCalibration();
            }

            Debug.Log("[ARIndoorNavigation] Plane detection started. Tap on a detected plane to place the map.");
        }

        private void HandlePlaneSelected(Vector3 hitPosition, Pose hitPose)
        {
            if (currentState != NavigationState.DetectingPlane)
                return;

            planeDetector.SetPlaneDetectionEnabled(false);

            LoadMap();
            PlaceMapAtPosition(hitPosition, hitPose.rotation);

            if (groundCalibrator != null)
            {
                groundCalibrator.ForceCalibration(hitPosition.y);
                lastGroundHeight = hitPosition.y;
            }
        }

        public void LoadMap()
        {
            if (string.IsNullOrEmpty(mapResourcePath))
            {
                Debug.LogError("[ARIndoorNavigation] Map resource path is not set.");
                return;
            }

            SetState(NavigationState.MapLoading);
            mapLoader.mapScale = mapScale;
            mapLoader.LoadMapFromResources(mapResourcePath);
        }

        private void HandleMapLoaded(GameObject mapObject)
        {
            SetState(NavigationState.Ready);
            Debug.Log("[ARIndoorNavigation] Map loaded successfully.");

            if (!isMapPlaced)
            {
                PlaceMapAtPosition(Vector3.zero, Quaternion.identity);
            }

            if (obstacleManager != null)
            {
                obstacleManager.Setup(mapLoader, pathRenderer, mapLoader.Pathfinder);
            }

            if (autoSelectDestination && !string.IsNullOrEmpty(defaultDestination))
            {
                SetDestination(defaultDestination);
            }

            if (enableDynamicAvoidance && obstacleManager != null)
            {
                obstacleManager.SetDetectionEnabled(true);
            }
        }

        private void HandleMapLoadFailed(string errorMessage)
        {
            SetState(NavigationState.Idle);
            Debug.LogError($"[ARIndoorNavigation] Map load failed: {errorMessage}");
        }

        public void PlaceMapAtPosition(Vector3 position, Quaternion rotation)
        {
            if (mapLoader.CurrentMap == null)
            {
                Debug.LogWarning("[ARIndoorNavigation] Map is not loaded yet.");
                return;
            }

            float adjustedHeight = position.y;

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                adjustedHeight = groundCalibrator.CurrentGroundHeight + mapHeightOffset;
            }

            mapLoader.SetMapPosition(new Vector3(position.x, adjustedHeight, position.z));
            mapLoader.SetMapRotation(rotation);

            isMapPlaced = true;
            Debug.Log("[ARIndoorNavigation] Map placed at detected plane position.");
        }

        public void SetDestination(string roomName)
        {
            Vector3 destination = mapLoader.GetRoomPosition(roomName);

            if (destination == Vector3.zero)
            {
                Debug.LogError($"[ARIndoorNavigation] Room not found: {roomName}");
                return;
            }

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                destination = new Vector3(destination.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, destination.z);
            }

            selectedDestination = destination;
            Debug.Log($"[ARIndoorNavigation] Destination set: {roomName} at {destination}");
        }

        public void SetDestination(Vector3 worldPosition)
        {
            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                worldPosition = new Vector3(worldPosition.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, worldPosition.z);
            }

            selectedDestination = worldPosition;
            Debug.Log($"[ARIndoorNavigation] Destination set at: {worldPosition}");
        }

        public void StartNavigation()
        {
            if (!selectedDestination.HasValue)
            {
                Debug.LogWarning("[ARIndoorNavigation] No destination selected.");
                return;
            }

            if (!currentPosition.HasValue)
            {
                currentPosition = GetUserPosition();
            }

            Vector3 startPos = currentPosition.Value;
            Vector3 endPos = selectedDestination.Value;

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                startPos = new Vector3(startPos.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, startPos.z);
                endPos = new Vector3(endPos.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, endPos.z);
            }

            List<Vector3> path = mapLoader.FindPath(startPos, endPos);

            if (path == null || path.Count == 0)
            {
                Debug.LogWarning("[ARIndoorNavigation] Failed to find path.");
                return;
            }

            SetState(NavigationState.Navigating);
            pathRenderer.DrawPath(path);

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                pathRenderer.AdjustPathToGroundHeight(groundCalibrator.CurrentGroundHeight);
            }

            if (enableDynamicAvoidance && obstacleManager != null)
            {
                obstacleManager.SetCurrentPath(path, startPos, endPos);
            }

            OnNavigationStarted?.Invoke(true);
            Debug.Log($"[ARIndoorNavigation] Navigation started. Path has {path.Count} points.");
        }

        public void StartNavigation(Vector3 from, Vector3 to)
        {
            currentPosition = from;
            selectedDestination = to;

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                from = new Vector3(from.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, from.z);
                to = new Vector3(to.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, to.z);
            }

            List<Vector3> path = mapLoader.FindPath(from, to);

            if (path == null || path.Count == 0)
            {
                Debug.LogWarning("[ARIndoorNavigation] Failed to find path.");
                return;
            }

            SetState(NavigationState.Navigating);
            pathRenderer.DrawPath(path);

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                pathRenderer.AdjustPathToGroundHeight(groundCalibrator.CurrentGroundHeight);
            }

            if (enableDynamicAvoidance && obstacleManager != null)
            {
                obstacleManager.SetCurrentPath(path, from, to);
            }

            OnNavigationStarted?.Invoke(true);
        }

        public void StartNavigation(string fromRoom, string toRoom)
        {
            Vector3 from = mapLoader.GetRoomPosition(fromRoom);
            Vector3 to = mapLoader.GetRoomPosition(toRoom);

            if (from == Vector3.zero || to == Vector3.zero)
            {
                Debug.LogWarning("[ARIndoorNavigation] Invalid room names.");
                return;
            }

            StartNavigation(from, to);
        }

        public void ClearNavigation()
        {
            pathRenderer.ClearPath();
            selectedDestination = null;

            if (obstacleManager != null)
            {
                obstacleManager.ClearCurrentPath();
            }

            if (currentState == NavigationState.Navigating)
            {
                SetState(NavigationState.Ready);
                OnNavigationEnded?.Invoke();
            }

            Debug.Log("[ARIndoorNavigation] Navigation cleared.");
        }

        public void ResetAll()
        {
            ClearNavigation();
            mapLoader.UnloadMap();
            planeDetector.ClearDetectedPlanes();

            if (groundCalibrator != null)
            {
                groundCalibrator.ResetCalibration();
            }

            if (obstacleManager != null)
            {
                obstacleManager.ClearAllObstacles();
            }

            isMapPlaced = false;
            currentPosition = null;
            selectedDestination = null;
            lastGroundHeight = 0f;

            SetState(NavigationState.Idle);
            Debug.Log("[ARIndoorNavigation] System reset.");
        }

        private void HandleGroundHeightUpdated(float newHeight)
        {
            OnGroundHeightUpdated?.Invoke(newHeight);

            if (!enableGroundTracking) return;
            if (currentState != NavigationState.Navigating) return;
            if (Time.time - lastHeightAdjustmentTime < heightAdjustmentDelay) return;

            float heightDiff = Mathf.Abs(newHeight - lastGroundHeight);

            if (heightDiff > heightAdjustmentThreshold)
            {
                lastGroundHeight = newHeight;
                lastHeightAdjustmentTime = Time.time;

                pathRenderer.AdjustPathToGroundHeight(newHeight);

                if (selectedDestination.HasValue)
                {
                    Vector3 dest = selectedDestination.Value;
                    dest = new Vector3(dest.x, newHeight + mapHeightOffset, dest.z);
                    selectedDestination = dest;
                }

                if (mapLoader.CurrentMap != null && isMapPlaced)
                {
                    Vector3 mapPos = mapLoader.CurrentMap.transform.position;
                    mapPos = new Vector3(mapPos.x, newHeight + mapHeightOffset, mapPos.z);
                    mapLoader.SetMapPosition(mapPos);
                }
            }
        }

        private void HandlePathReplanned(List<Vector3> newPath)
        {
            Debug.Log($"[ARIndoorNavigation] Path replanned. New path has {newPath.Count} points.");

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                pathRenderer.AdjustPathToGroundHeight(groundCalibrator.CurrentGroundHeight);
            }
        }

        public void ToggleGroundTracking()
        {
            enableGroundTracking = !enableGroundTracking;
            pathRenderer.enableGroundFollowing = enableGroundTracking;

            if (groundCalibrator != null)
            {
                if (enableGroundTracking)
                    groundCalibrator.StartCalibration();
                else
                    groundCalibrator.StopCalibration();
            }

            Debug.Log($"[ARIndoorNavigation] Ground tracking: {(enableGroundTracking ? "Enabled" : "Disabled")}");
        }

        public void ToggleDynamicAvoidance()
        {
            enableDynamicAvoidance = !enableDynamicAvoidance;

            if (obstacleManager != null)
            {
                obstacleManager.SetDetectionEnabled(enableDynamicAvoidance);
            }

            Debug.Log($"[ARIndoorNavigation] Dynamic avoidance: {(enableDynamicAvoidance ? "Enabled" : "Disabled")}");
        }

        private void UpdateUserPosition()
        {
            if (arSessionOrigin == null) return;

            Vector3 userPos = GetUserPosition();

            if (!currentPosition.HasValue)
            {
                currentPosition = userPos;
            }

            if (currentState == NavigationState.Navigating && pathRenderer.GetCurrentPath() != null)
            {
                float distanceToDestination = Vector3.Distance(userPos, selectedDestination.Value);

                if (distanceToDestination < 0.3f)
                {
                    Debug.Log("[ARIndoorNavigation] Destination reached!");
                    ClearNavigation();
                }
            }
        }

        private Vector3 GetUserPosition()
        {
            if (arSessionOrigin == null) return Vector3.zero;

            Transform cameraTransform = arSessionOrigin.GetComponentInChildren<Camera>()?.transform;
            if (cameraTransform != null)
            {
                Vector3 pos = new Vector3(cameraTransform.position.x, cameraTransform.position.y - userHeight, cameraTransform.position.z);

                if (groundCalibrator != null && groundCalibrator.IsCalibrated)
                {
                    pos = new Vector3(pos.x, groundCalibrator.CurrentGroundHeight, pos.z);
                }

                return pos;
            }

            return arSessionOrigin.position;
        }

        private void SetState(NavigationState newState)
        {
            if (currentState != newState)
            {
                currentState = newState;
                OnStateChanged?.Invoke(newState);
                Debug.Log($"[ARIndoorNavigation] State changed to: {newState}");
            }
        }

        public List<string> GetAvailableRooms()
        {
            return mapLoader.GetRoomNames();
        }

        public Dictionary<string, Vector3> GetRoomPositions()
        {
            return mapLoader.GetAllRoomPositions();
        }

        public Vector3 GetRoomPosition(string roomName)
        {
            Vector3 pos = mapLoader.GetRoomPosition(roomName);

            if (groundCalibrator != null && groundCalibrator.IsCalibrated)
            {
                pos = new Vector3(pos.x, groundCalibrator.CurrentGroundHeight + mapHeightOffset, pos.z);
            }

            return pos;
        }

        public DynamicObstacle AddObstacle(Vector3 position, float radius)
        {
            if (obstacleManager != null)
            {
                return obstacleManager.AddObstacle(position, radius);
            }
            return null;
        }

        public void RemoveObstacle(int obstacleId)
        {
            obstacleManager?.RemoveObstacle(obstacleId);
        }

        private void OnGUI()
        {
            if (!showDebugUI) return;

            GUILayout.BeginArea(new Rect(10, 10, 300, 550));
            GUILayout.Label($"[AR Indoor Navigation]", GUILayout.Width(250));
            GUILayout.Space(5);

            GUILayout.Label($"State: {currentState}", GUILayout.Width(250));
            GUILayout.Label($"Map Loaded: {IsMapLoaded}", GUILayout.Width(250));
            GUILayout.Label($"Map Placed: {isMapPlaced}", GUILayout.Width(250));

            if (groundCalibrator != null)
            {
                GUILayout.Label($"Ground Calibrated: {groundCalibrator.IsCalibrated}", GUILayout.Width(250));
                GUILayout.Label($"Ground Height: {groundCalibrator.CurrentGroundHeight:F4}", GUILayout.Width(250));
                GUILayout.Label($"Ground Tracking: {enableGroundTracking}", GUILayout.Width(250));
            }

            GUILayout.Label($"Dynamic Avoidance: {enableDynamicAvoidance}", GUILayout.Width(250));
            GUILayout.Label($"Active Obstacles: {ActiveObstacleCount}", GUILayout.Width(250));

            GUILayout.Space(10);

            if (GUILayout.Button("Start Detection (L)", GUILayout.Width(200), GUILayout.Height(30)))
            {
                StartPlaneDetection();
            }

            if (GUILAY.Button("Load Map (M)", GUILayout.Width(200), GUILayout.Height(30)))
            {
                LoadMap();
            }

            if (GUILayout.Button("Navigate (N)", GUILayout.Width(200), GUILayout.Height(30)))
            {
                StartNavigation();
            }

            if (GUILayout.Button("Clear Path (C)", GUILayout.Width(200), GUILayout.Height(30)))
            {
                ClearNavigation();
            }

            if (GUILayout.Button($"Ground Tracking (G): {enableGroundTracking}", GUILayout.Width(200), GUILayout.Height(30)))
            {
                ToggleGroundTracking();
            }

            if (GUILayout.Button($"Dynamic Avoid (O): {enableDynamicAvoidance}", GUILayout.Width(200), GUILayout.Height(30)))
            {
                ToggleDynamicAvoidance();
            }

            if (GUILayout.Button("Reset (R)", GUILayout.Width(200), GUILayout.Height(30)))
            {
                ResetAll();
            }

            GUILayout.Space(10);

            if (IsMapLoaded)
            {
                var rooms = GetAvailableRooms();
                GUILayout.Label($"Rooms ({rooms.Count}):", GUILayout.Width(250));

                foreach (var room in rooms)
                {
                    if (GUILayout.Button($"  -> {room}", GUILayout.Width(180), GUILayout.Height(25)))
                    {
                        SetDestination(room);
                    }
                }
            }

            GUILayout.EndArea();
        }
    }
}
