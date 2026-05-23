using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class MapLoader : MonoBehaviour
    {
        public event Action<GameObject> OnMapLoaded;
        public event Action<string> OnMapLoadFailed;
        public event Action<float> OnLoadProgress;

        [Header("Map Settings")]
        public string defaultMapPath;
        public float mapScale = 1f;
        public float floorHeight = 0f;
        public bool centerMap = true;

        [Header("Obstacle Settings")]
        public float wallThickness = 0.02f;
        public float wallHeight = 0.05f;

        private SVGParser svgParser;
        private MeshGenerator meshGenerator;
        private SVGParser.SVGData currentMapData;
        private GameObject currentMapObject;
        private AStarPathfinder pathfinder;

        public GameObject CurrentMap => currentMapObject;
        public SVGParser.SVGData MapData => currentMapData;
        public AStarPathfinder Pathfinder => pathfinder;

        private void Awake()
        {
            svgParser = new SVGParser();
        }

        public void LoadMapFromResources(string resourcePath)
        {
            StartCoroutine(LoadMapCoroutine(resourcePath, true));
        }

        public void LoadMapFromFile(string filePath)
        {
            StartCoroutine(LoadMapCoroutine(filePath, false));
        }

        private System.Collections.IEnumerator LoadMapCoroutine(string path, bool fromResources)
        {
            OnLoadProgress?.Invoke(0f);

            string svgContent;

            if (fromResources)
            {
                TextAsset textAsset = Resources.Load<TextAsset>(path);
                if (textAsset == null)
                {
                    OnMapLoadFailed?.Invoke($"Map resource not found: {path}");
                    yield break;
                }
                svgContent = textAsset.text;
            }
            else
            {
                if (!File.Exists(path))
                {
                    OnMapLoadFailed?.Invoke($"Map file not found: {path}");
                    yield break;
                }
                svgContent = File.ReadAllText(path);
            }

            OnLoadProgress?.Invoke(0.3f);

            string tempPath = Path.Combine(Application.temporaryCachePath, "temp_map.svg");
            File.WriteAllText(tempPath, svgContent);

            yield return null;

            currentMapData = svgParser.ParseSVG(tempPath);

            if (currentMapData == null)
            {
                OnMapLoadFailed?.Invoke("Failed to parse SVG data");
                yield break;
            }

            OnLoadProgress?.Invoke(0.6f);

            meshGenerator = new MeshGenerator(currentMapData);

            yield return null;

            currentMapObject = meshGenerator.GenerateMapObject();

            if (currentMapObject == null)
            {
                OnMapLoadFailed?.Invoke("Failed to generate map mesh");
                yield break;
            }

            OnLoadProgress?.Invoke(0.8f);

            currentMapObject.transform.localScale = Vector3.one * mapScale;

            if (!centerMap)
            {
                Vector3 offset = new Vector3(
                    (currentMapData.MapMin.x + currentMapData.MapMax.x) / 2f,
                    0,
                    (currentMapData.MapMin.y + currentMapData.MapMax.y) / 2f
                );
                currentMapObject.transform.position -= offset;
            }

            currentMapObject.transform.position = new Vector3(
                currentMapObject.transform.position.x,
                floorHeight,
                currentMapObject.transform.position.z
            );

            InitializePathfinder();

            OnLoadProgress?.Invoke(1f);

            OnMapLoaded?.Invoke(currentMapObject);

            File.Delete(tempPath);
        }

        private void InitializePathfinder()
        {
            Vector3 mapMin = new Vector3(currentMapData.MapMin.x, 0, currentMapData.MapMin.y);
            Vector3 mapMax = new Vector3(currentMapData.MapMax.x, 0, currentMapData.MapMax.y);

            Vector3 offset = centerMap ? Vector3.zero : new Vector3(
                -(currentMapData.MapMin.x + currentMapData.MapMax.x) / 2f,
                0,
                -(currentMapData.MapMin.y + currentMapData.MapMax.y) / 2f
            );

            pathfinder = new AStarPathfinder(mapMin + offset, mapMax + offset, 0.03f);

            pathfinder.SetWalls(currentMapData.Walls, wallThickness);
        }

        public Vector3 GetRoomPosition(string roomName)
        {
            if (currentMapData == null)
                return Vector3.zero;

            foreach (var room in currentMapData.Rooms)
            {
                if (room.Name.Equals(roomName, StringComparison.OrdinalIgnoreCase) ||
                    room.Id.Equals(roomName, StringComparison.OrdinalIgnoreCase))
                {
                    Vector3 roomPos = new Vector3(room.Center.x, floorHeight + 0.01f, room.Center.y);

                    if (centerMap)
                    {
                        Vector3 offset = new Vector3(
                            -(currentMapData.MapMin.x + currentMapData.MapMax.x) / 2f,
                            0,
                            -(currentMapData.MapMin.y + currentMapData.MapMax.y) / 2f
                        );
                        roomPos += offset;
                    }

                    return roomPos * mapScale;
                }
            }

            return Vector3.zero;
        }

        public List<string> GetRoomNames()
        {
            List<string> names = new List<string>();

            if (currentMapData != null)
            {
                foreach (var room in currentMapData.Rooms)
                {
                    names.Add(room.Name);
                }
            }

            return names;
        }

        public Dictionary<string, Vector3> GetAllRoomPositions()
        {
            Dictionary<string, Vector3> positions = new Dictionary<string, Vector3>();

            if (currentMapData != null)
            {
                Vector3 offset = centerMap ? new Vector3(
                    -(currentMapData.MapMin.x + currentMapData.MapMax.x) / 2f,
                    0,
                    -(currentMapData.MapMin.y + currentMapData.MapMax.y) / 2f
                ) : Vector3.zero;

                foreach (var room in currentMapData.Rooms)
                {
                    Vector3 roomPos = new Vector3(room.Center.x, floorHeight + 0.01f, room.Center.y);
                    positions[room.Name] = (roomPos + offset) * mapScale;
                }
            }

            return positions;
        }

        public List<Vector3> FindPath(Vector3 start, Vector3 end)
        {
            if (pathfinder == null)
                return null;

            List<Vector3> path = pathfinder.FindPath(start, end);

            if (path != null && path.Count > 0)
            {
                path = pathfinder.SmoothPath(path, 5, 0.3f);
            }

            return path;
        }

        public void UnloadMap()
        {
            if (currentMapObject != null)
            {
                Destroy(currentMapObject);
                currentMapObject = null;
            }

            currentMapData = null;
            pathfinder = null;
        }

        public void SetMapVisible(bool visible)
        {
            if (currentMapObject != null)
            {
                currentMapObject.SetActive(visible);
            }
        }

        public void SetMapPosition(Vector3 position)
        {
            if (currentMapObject != null)
            {
                currentMapObject.transform.position = position;
            }
        }

        public void SetMapRotation(Quaternion rotation)
        {
            if (currentMapObject != null)
            {
                currentMapObject.transform.rotation = rotation;
            }
        }

        public void SetMapScale(float scale)
        {
            mapScale = scale;
            if (currentMapObject != null)
            {
                currentMapObject.transform.localScale = Vector3.one * scale;
            }
        }
    }
}
