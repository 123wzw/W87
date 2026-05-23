using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class AStarPathfinder
    {
        public class Node
        {
            public Vector3 Position;
            public float G;
            public float H;
            public float F => G + H;
            public Node Parent;
            public List<Node> Neighbors = new List<Node>();
            public bool IsWalkable = true;
            public bool IsDynamicObstacle = false;

            public Node(Vector3 position)
            {
                Position = position;
            }
        }

        public class Grid
        {
            public Node[,] Nodes;
            public int Width;
            public int Height;
            public float CellSize;
            public Vector3 Origin;

            public Grid(int width, int height, float cellSize, Vector3 origin)
            {
                Width = width;
                Height = height;
                CellSize = cellSize;
                Origin = origin;
                Nodes = new Node[width, height];

                for (int x = 0; x < width; x++)
                {
                    for (int y = 0; y < height; y++)
                    {
                        Vector3 worldPos = new Vector3(
                            origin.x + x * cellSize + cellSize / 2f,
                            origin.y,
                            origin.z + y * cellSize + cellSize / 2f
                        );
                        Nodes[x, y] = new Node(worldPos);
                    }
                }

                ConnectNeighbors();
            }

            private void ConnectNeighbors()
            {
                for (int x = 0; x < Width; x++)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        Node current = Nodes[x, y];

                        if (x > 0) current.Neighbors.Add(Nodes[x - 1, y]);
                        if (x < Width - 1) current.Neighbors.Add(Nodes[x + 1, y]);
                        if (y > 0) current.Neighbors.Add(Nodes[x, y - 1]);
                        if (y < Height - 1) current.Neighbors.Add(Nodes[x, y + 1]);

                        if (x > 0 && y > 0) current.Neighbors.Add(Nodes[x - 1, y - 1]);
                        if (x > 0 && y < Height - 1) current.Neighbors.Add(Nodes[x - 1, y + 1]);
                        if (x < Width - 1 && y > 0) current.Neighbors.Add(Nodes[x + 1, y - 1]);
                        if (x < Width - 1 && y < Height - 1) current.Neighbors.Add(Nodes[x + 1, y + 1]);
                    }
                }
            }

            public Node GetNodeFromWorldPosition(Vector3 worldPos)
            {
                float percentX = (worldPos.x - Origin.x) / (Width * CellSize);
                float percentY = (worldPos.z - Origin.z) / (Height * CellSize);

                percentX = Mathf.Clamp01(percentX);
                percentY = Mathf.Clamp01(percentY);

                int x = Mathf.RoundToInt((Width - 1) * percentX);
                int y = Mathf.RoundToInt((Height - 1) * percentY);

                return Nodes[x, y];
            }
        }

        private Grid grid;
        private float obstacleCheckRadius = 0.05f;
        private List<Node> dynamicObstacleNodes = new List<Node>();
        private Dictionary<int, List<Node>> obstacleNodeMap = new Dictionary<int, List<Node>>();

        public AStarPathfinder(Vector3 mapMin, Vector3 mapMax, float cellSize = 0.05f)
        {
            int width = Mathf.CeilToInt((mapMax.x - mapMin.x) / cellSize);
            int height = Mathf.CeilToInt((mapMax.z - mapMin.z) / cellSize);

            grid = new Grid(width, height, cellSize, mapMin);
        }

        public void SetObstacles(List<Vector3> obstaclePositions, float obstacleRadius)
        {
            foreach (var pos in obstaclePositions)
            {
                Node node = grid.GetNodeFromWorldPosition(pos);
                if (node != null)
                {
                    node.IsWalkable = false;

                    int radius = Mathf.CeilToInt(obstacleRadius / grid.CellSize);
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        for (int dy = -radius; dy <= radius; dy++)
                        {
                            Vector3 checkPos = node.Position + new Vector3(dx * grid.CellSize, 0, dy * grid.CellSize);
                            Node nearbyNode = grid.GetNodeFromWorldPosition(checkPos);
                            if (nearbyNode != null)
                            {
                                float dist = Vector3.Distance(pos, nearbyNode.Position);
                                if (dist <= obstacleRadius)
                                    nearbyNode.IsWalkable = false;
                            }
                        }
                    }
                }
            }
        }

        public void SetDynamicObstacle(int obstacleId, Vector3 position, float radius)
        {
            ClearDynamicObstacle(obstacleId);

            List<Node> affectedNodes = new List<Node>();

            Node node = grid.GetNodeFromWorldPosition(position);
            if (node != null)
            {
                int radius = Mathf.CeilToInt(radius / grid.CellSize);
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        Vector3 checkPos = position + new Vector3(dx * grid.CellSize, 0, dy * grid.CellSize);
                        Node nearbyNode = grid.GetNodeFromWorldPosition(checkPos);
                        if (nearbyNode != null)
                        {
                            float dist = Vector3.Distance(position, nearbyNode.Position);
                            if (dist <= radius && nearbyNode.IsWalkable)
                            {
                                nearbyNode.IsWalkable = false;
                                nearbyNode.IsDynamicObstacle = true;
                                affectedNodes.Add(nearbyNode);
                                dynamicObstacleNodes.Add(nearbyNode);
                            }
                        }
                    }
                }
            }

            obstacleNodeMap[obstacleId] = affectedNodes;
        }

        public void UpdateDynamicObstacle(int obstacleId, Vector3 newPosition, float radius)
        {
            ClearDynamicObstacle(obstacleId);
            SetDynamicObstacle(obstacleId, newPosition, radius);
        }

        public void ClearDynamicObstacle(int obstacleId)
        {
            if (obstacleNodeMap.TryGetValue(obstacleId, out List<Node> nodes))
            {
                foreach (var node in nodes)
                {
                    if (node != null && node.IsDynamicObstacle)
                    {
                        node.IsWalkable = true;
                        node.IsDynamicObstacle = false;
                        dynamicObstacleNodes.Remove(node);
                    }
                }

                obstacleNodeMap.Remove(obstacleId);
            }
        }

        public void ClearAllDynamicObstacles()
        {
            foreach (var node in dynamicObstacleNodes)
            {
                if (node != null)
                {
                    node.IsWalkable = true;
                    node.IsDynamicObstacle = false;
                }
            }

            dynamicObstacleNodes.Clear();
            obstacleNodeMap.Clear();
        }

        public void SetWalls(List<Vector2[]> wallPaths, float wallWidth)
        {
            foreach (var path in wallPaths)
            {
                for (int i = 0; i < path.Length - 1; i++)
                {
                    Vector3 start = new Vector3(path[i].x, 0, path[i].y);
                    Vector3 end = new Vector3(path[i + 1].x, 0, path[i + 1].y);

                    MarkLineAsObstacle(start, end, wallWidth);
                }
            }
        }

        private void MarkLineAsObstacle(Vector3 start, Vector3 end, float width)
        {
            float distance = Vector3.Distance(start, end);
            int steps = Mathf.CeilToInt(distance / grid.CellSize);

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector3 point = Vector3.Lerp(start, end, t);

                Node node = grid.GetNodeFromWorldPosition(point);
                if (node != null)
                {
                    node.IsWalkable = false;
                }

                int radius = Mathf.CeilToInt(width / 2f / grid.CellSize);
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        Vector3 checkPos = point + new Vector3(dx * grid.CellSize, 0, dy * grid.CellSize);
                        Node nearbyNode = grid.GetNodeFromWorldPosition(checkPos);
                        if (nearbyNode != null)
                        {
                            float dist = Vector3.Distance(point, nearbyNode.Position);
                            if (dist <= width / 2f)
                                nearbyNode.IsWalkable = false;
                        }
                    }
                }
            }
        }

        public List<Vector3> FindPath(Vector3 startPos, Vector3 endPos)
        {
            Node startNode = grid.GetNodeFromWorldPosition(startPos);
            Node endNode = grid.GetNodeFromWorldPosition(endPos);

            if (startNode == null || endNode == null)
            {
                Debug.LogError("Start or end node is null");
                return null;
            }

            if (!startNode.IsWalkable)
            {
                startNode = FindNearestWalkableNode(startNode);
            }

            if (!endNode.IsWalkable)
            {
                endNode = FindNearestWalkableNode(endNode);
            }

            if (startNode == null || endNode == null)
            {
                Debug.LogError("No walkable start or end node found");
                return null;
            }

            List<Node> openSet = new List<Node>();
            HashSet<Node> closedSet = new HashSet<Node>();

            startNode.G = 0;
            startNode.H = CalculateHeuristic(startNode, endNode);
            startNode.Parent = null;

            openSet.Add(startNode);

            while (openSet.Count > 0)
            {
                Node current = GetLowestFCostNode(openSet);

                if (current == endNode)
                {
                    return RetracePath(startNode, endNode);
                }

                openSet.Remove(current);
                closedSet.Add(current);

                foreach (Node neighbor in current.Neighbors)
                {
                    if (!neighbor.IsWalkable || closedSet.Contains(neighbor))
                        continue;

                    float tentativeG = current.G + CalculateDistance(current, neighbor);

                    if (!openSet.Contains(neighbor) || tentativeG < neighbor.G)
                    {
                        neighbor.G = tentativeG;
                        neighbor.H = CalculateHeuristic(neighbor, endNode);
                        neighbor.Parent = current;

                        if (!openSet.Contains(neighbor))
                            openSet.Add(neighbor);
                    }
                }
            }

            Debug.LogWarning("Path not found");
            return null;
        }

        private Node FindNearestWalkableNode(Node start)
        {
            int maxRadius = Mathf.Max(grid.Width, grid.Height);

            for (int radius = 1; radius <= maxRadius; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dy) != radius)
                            continue;

                        Vector3 checkPos = start.Position + new Vector3(dx * grid.CellSize, 0, dy * grid.CellSize);
                        Node node = grid.GetNodeFromWorldPosition(checkPos);
                        if (node != null && node.IsWalkable)
                            return node;
                    }
                }
            }

            return null;
        }

        private Node GetLowestFCostNode(List<Node> nodes)
        {
            Node lowest = nodes[0];
            for (int i = 1; i < nodes.Count; i++)
            {
                if (nodes[i].F < lowest.F)
                    lowest = nodes[i];
            }
            return lowest;
        }

        private float CalculateHeuristic(Node a, Node b)
        {
            float dx = Mathf.Abs(a.Position.x - b.Position.x);
            float dz = Mathf.Abs(a.Position.z - b.Position.z);
            return (dx + dz) * 10f + Mathf.Min(dx, dz) * 4f;
        }

        private float CalculateDistance(Node a, Node b)
        {
            float dx = Mathf.Abs(a.Position.x - b.Position.x);
            float dz = Mathf.Abs(a.Position.z - b.Position.z);

            if (dx > dz)
                return 14 * dz + 10 * (dx - dz);
            else
                return 14 * dx + 10 * (dz - dx);
        }

        private List<Vector3> RetracePath(Node start, Node end)
        {
            List<Node> path = new List<Node>();
            Node current = end;

            while (current != start)
            {
                path.Add(current);
                current = current.Parent;
            }
            path.Add(start);

            path.Reverse();

            List<Vector3> waypoints = new List<Vector3>();
            foreach (Node node in path)
            {
                waypoints.Add(node.Position);
            }

            return SimplifyPath(waypoints);
        }

        private List<Vector3> SimplifyPath(List<Vector3> path)
        {
            if (path.Count <= 2)
                return path;

            List<Vector3> simplified = new List<Vector3> { path[0] };
            Vector3 oldDirection = Vector3.zero;

            for (int i = 1; i < path.Count - 1; i++)
            {
                Vector3 newDirection = path[i + 1] - path[i];
                if (newDirection != oldDirection)
                {
                    simplified.Add(path[i]);
                }
                oldDirection = newDirection;
            }

            simplified.Add(path[path.Count - 1]);
            return simplified;
        }

        public List<Vector3> SmoothPath(List<Vector3> path, int iterations = 3, float smoothness = 0.5f)
        {
            if (path.Count <= 2)
                return path;

            List<Vector3> smoothed = new List<Vector3>(path);

            for (int iter = 0; iter < iterations; iter++)
            {
                for (int i = 1; i < smoothed.Count - 1; i++)
                {
                    Vector3 prev = smoothed[i - 1];
                    Vector3 curr = smoothed[i];
                    Vector3 next = smoothed[i + 1];

                    Vector3 avg = (prev + curr + next) / 3f;
                    smoothed[i] = Vector3.Lerp(curr, avg, smoothness);
                }
            }

            return smoothed;
        }

        public Grid GetGrid()
        {
            return grid;
        }

        public int GetDynamicObstacleCount()
        {
            return obstacleNodeMap.Count;
        }
    }
}
