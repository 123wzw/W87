using System.Collections.Generic;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class MeshGenerator
    {
        private SVGParser.SVGData svgData;
        private float wallHeight = 0.05f;
        private float floorThickness = 0.01f;

        public MeshGenerator(SVGParser.SVGData data)
        {
            svgData = data;
        }

        public GameObject GenerateMapObject()
        {
            GameObject mapObject = new GameObject("IndoorMap");
            mapObject.tag = "Map";

            GameObject floorObject = GenerateFloor();
            floorObject.transform.SetParent(mapObject.transform, false);

            GameObject wallsObject = GenerateWalls();
            wallsObject.transform.SetParent(mapObject.transform, false);

            GameObject roomsObject = GenerateRooms();
            roomsObject.transform.SetParent(mapObject.transform, false);

            GameObject pathNodesObject = GeneratePathNodes();
            pathNodesObject.transform.SetParent(mapObject.transform, false);

            CenterMap(mapObject);

            return mapObject;
        }

        private GameObject GenerateFloor()
        {
            GameObject floor = new GameObject("Floor");

            MeshFilter meshFilter = floor.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = floor.AddComponent<MeshRenderer>();

            Vector2 size = svgData.MapMax - svgData.MapMin;
            Vector3 center = new Vector3(
                (svgData.MapMin.x + svgData.MapMax.x) / 2f,
                -floorThickness / 2f,
                (svgData.MapMin.y + svgData.MapMax.y) / 2f
            );

            meshFilter.mesh = CreatePlaneMesh(size.x, size.y, floorThickness);
            floor.transform.position = center;

            Material floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            floorMaterial.color = new Color(0.9f, 0.9f, 0.9f, 1f);
            meshRenderer.material = floorMaterial;

            return floor;
        }

        private GameObject GenerateWalls()
        {
            GameObject wallsGroup = new GameObject("Walls");

            Material wallMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            wallMaterial.color = new Color(0.6f, 0.6f, 0.6f, 1f);

            foreach (var wallPath in svgData.Walls)
            {
                GameObject wallObject = CreateWallFromPath(wallPath, wallMaterial);
                wallObject.transform.SetParent(wallsGroup.transform, false);
            }

            return wallsGroup;
        }

        private GameObject CreateWallFromPath(Vector2[] path, Material material)
        {
            GameObject wall = new GameObject("Wall");

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector2 p1 = path[i];
                Vector2 p2 = path[i + 1];

                Vector3 v1 = new Vector3(p1.x, 0, p1.y);
                Vector3 v2 = new Vector3(p2.x, 0, p2.y);
                Vector3 v3 = new Vector3(p2.x, wallHeight, p2.y);
                Vector3 v4 = new Vector3(p1.x, wallHeight, p1.y);

                int startIndex = vertices.Count;
                vertices.Add(v1);
                vertices.Add(v2);
                vertices.Add(v3);
                vertices.Add(v4);

                triangles.Add(startIndex);
                triangles.Add(startIndex + 1);
                triangles.Add(startIndex + 2);
                triangles.Add(startIndex);
                triangles.Add(startIndex + 2);
                triangles.Add(startIndex + 3);

                triangles.Add(startIndex + 1);
                triangles.Add(startIndex);
                triangles.Add(startIndex + 3);
                triangles.Add(startIndex + 1);
                triangles.Add(startIndex + 3);
                triangles.Add(startIndex + 2);
            }

            Mesh mesh = new Mesh
            {
                vertices = vertices.ToArray(),
                triangles = triangles.ToArray()
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            MeshFilter meshFilter = wall.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = wall.AddComponent<MeshRenderer>();
            meshFilter.mesh = mesh;
            meshRenderer.material = material;

            return wall;
        }

        private GameObject GenerateRooms()
        {
            GameObject roomsGroup = new GameObject("Rooms");

            Material roomMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            roomMaterial.color = new Color(0.85f, 0.85f, 0.9f, 0.3f);

            foreach (var room in svgData.Rooms)
            {
                GameObject roomObject = CreateRoomObject(room, roomMaterial);
                roomObject.transform.SetParent(roomsGroup.transform, false);
            }

            return roomsGroup;
        }

        private GameObject CreateRoomObject(SVGParser.Room room, Material material)
        {
            GameObject roomObj = new GameObject($"Room_{room.Name}");

            RoomData roomData = roomObj.AddComponent<RoomData>();
            roomData.RoomId = room.Id;
            roomData.RoomName = room.Name;
            roomData.Center = new Vector3(room.Center.x, 0, room.Center.y);
            roomData.Boundary = room.Boundary;

            if (room.Boundary != null && room.Boundary.Length >= 3)
            {
                MeshFilter meshFilter = roomObj.AddComponent<MeshFilter>();
                MeshRenderer meshRenderer = roomObj.AddComponent<MeshRenderer>();

                meshFilter.mesh = CreatePolygonMesh(room.Boundary, 0.001f);
                meshRenderer.material = material;
            }

            GameObject waypointGroup = new GameObject("Waypoints");
            waypointGroup.transform.SetParent(roomObj.transform, false);

            foreach (var wp in room.Waypoints)
            {
                GameObject waypoint = new GameObject($"Waypoint_{room.Name}");
                waypoint.transform.position = new Vector3(wp.x, 0, wp.y);
                waypoint.tag = "Waypoint";
                waypoint.transform.SetParent(waypointGroup.transform, false);

                WaypointData wpData = waypoint.AddComponent<WaypointData>();
                wpData.RoomName = room.Name;
            }

            return roomObj;
        }

        private GameObject GeneratePathNodes()
        {
            GameObject pathNodesGroup = new GameObject("PathNodes");

            Material nodeMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            nodeMaterial.color = new Color(1f, 0.8f, 0.2f, 0.8f);

            int nodeIndex = 0;
            foreach (var path in svgData.Paths)
            {
                for (int i = 0; i < path.Length; i++)
                {
                    GameObject node = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    node.name = $"PathNode_{nodeIndex}";
                    node.transform.position = new Vector3(path[i].x, 0.01f, path[i].y);
                    node.transform.localScale = Vector3.one * 0.02f;
                    node.tag = "PathNode";
                    node.transform.SetParent(pathNodesGroup.transform, false);

                    MeshRenderer renderer = node.GetComponent<MeshRenderer>();
                    renderer.material = nodeMaterial;

                    PathNodeData nodeData = node.AddComponent<PathNodeData>();
                    nodeData.NodeIndex = nodeIndex;
                    nodeData.WorldPosition = node.transform.position;

                    Collider col = node.GetComponent<Collider>();
                    if (col == null) col = node.AddComponent<SphereCollider>();
                    col.isTrigger = true;

                    nodeIndex++;
                }
            }

            return pathNodesGroup;
        }

        private Mesh CreatePlaneMesh(float width, float height, float thickness)
        {
            Mesh mesh = new Mesh();

            Vector3[] vertices = new Vector3[]
            {
                new Vector3(-width / 2, -thickness / 2, -height / 2),
                new Vector3(width / 2, -thickness / 2, -height / 2),
                new Vector3(width / 2, -thickness / 2, height / 2),
                new Vector3(-width / 2, -thickness / 2, height / 2),
                new Vector3(-width / 2, thickness / 2, -height / 2),
                new Vector3(width / 2, thickness / 2, -height / 2),
                new Vector3(width / 2, thickness / 2, height / 2),
                new Vector3(-width / 2, thickness / 2, height / 2)
            };

            int[] triangles = new int[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                1, 2, 6, 1, 6, 5,
                2, 3, 7, 2, 7, 6,
                3, 0, 4, 3, 4, 7
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        private Mesh CreatePolygonMesh(Vector2[] points, float height)
        {
            Mesh mesh = new Mesh();

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            for (int i = 0; i < points.Length; i++)
            {
                vertices.Add(new Vector3(points[i].x, 0, points[i].y));
                vertices.Add(new Vector3(points[i].x, height, points[i].y));
            }

            for (int i = 0; i < points.Length - 1; i++)
            {
                int baseIndex = i * 2;
                triangles.Add(baseIndex);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 1);

                triangles.Add(baseIndex + 1);
                triangles.Add(baseIndex + 2);
                triangles.Add(baseIndex + 3);
            }

            if (points.Length >= 3)
            {
                Vector3 center = Vector3.zero;
                foreach (var p in points)
                    center += new Vector3(p.x, height, p.y);
                center /= points.Length;

                int centerIndex = vertices.Count;
                vertices.Add(center);

                for (int i = 0; i < points.Length; i++)
                {
                    int current = i * 2 + 1;
                    int next = ((i + 1) % points.Length) * 2 + 1;
                    triangles.Add(centerIndex);
                    triangles.Add(current);
                    triangles.Add(next);
                }
            }

            mesh.vertices = vertices.ToArray();
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            return mesh;
        }

        private void CenterMap(GameObject mapObject)
        {
            Vector3 offset = new Vector3(
                -(svgData.MapMin.x + svgData.MapMax.x) / 2f,
                0,
                -(svgData.MapMin.y + svgData.MapMax.y) / 2f
            );

            mapObject.transform.position += offset;
        }

        public List<Vector3> GetAllWaypoints()
        {
            List<Vector3> waypoints = new List<Vector3>();

            foreach (var room in svgData.Rooms)
            {
                Vector3 center = new Vector3(room.Center.x, 0, room.Center.y);
                Vector3 offset = new Vector3(
                    -(svgData.MapMin.x + svgData.MapMax.x) / 2f,
                    0,
                    -(svgData.MapMin.y + svgData.MapMax.y) / 2f
                );
                waypoints.Add(center + offset);
            }

            return waypoints;
        }

        public Dictionary<string, Vector3> GetRoomWaypoints()
        {
            Dictionary<string, Vector3> roomWaypoints = new Dictionary<string, Vector3>();

            foreach (var room in svgData.Rooms)
            {
                Vector3 center = new Vector3(room.Center.x, 0, room.Center.y);
                Vector3 offset = new Vector3(
                    -(svgData.MapMin.x + svgData.MapMax.x) / 2f,
                    0,
                    -(svgData.MapMin.y + svgData.MapMax.y) / 2f
                );

                if (!roomWaypoints.ContainsKey(room.Name))
                    roomWaypoints[room.Name] = center + offset;
            }

            return roomWaypoints;
        }
    }

    public class RoomData : MonoBehaviour
    {
        public string RoomId;
        public string RoomName;
        public Vector3 Center;
        public Vector2[] Boundary;
    }

    public class WaypointData : MonoBehaviour
    {
        public string RoomName;
    }

    public class PathNodeData : MonoBehaviour
    {
        public int NodeIndex;
        public Vector3 WorldPosition;
    }
}
