using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class SVGParser
    {
        public class SVGData
        {
            public List<Vector2[]> Paths = new List<Vector2[]>();
            public List<Vector2[]> Walls = new List<Vector2[]>();
            public List<Room> Rooms = new List<Room>();
            public Vector2 MapMin;
            public Vector2 MapMax;
            public float Width;
            public float Height;
        }

        public class Room
        {
            public string Id;
            public string Name;
            public Vector2[] Boundary;
            public Vector2 Center;
            public List<Vector2> Waypoints = new List<Vector2>();
        }

        private const float SCALE_FACTOR = 0.01f;

        public SVGData ParseSVG(string svgFilePath)
        {
            SVGData data = new SVGData();

            if (!File.Exists(svgFilePath))
            {
                Debug.LogError($"SVG file not found: {svgFilePath}");
                return null;
            }

            XmlDocument doc = new XmlDocument();
            doc.Load(svgFilePath);

            XmlNamespaceManager nsmgr = new XmlNamespaceManager(doc.NameTable);
            nsmgr.AddNamespace("svg", "http://www.w3.org/2000/svg");

            XmlNode root = doc.SelectSingleNode("//svg:svg", nsmgr);
            if (root == null)
            {
                Debug.LogError("Invalid SVG file: No svg root element found");
                return null;
            }

            float.TryParse(root.Attributes["width"]?.Value, out data.Width);
            float.TryParse(root.Attributes["height"]?.Value, out data.Height);

            XmlNodeList pathNodes = root.SelectNodes("//svg:path", nsmgr);
            foreach (XmlNode pathNode in pathNodes)
            {
                string d = pathNode.Attributes["d"]?.Value;
                string id = pathNode.Attributes["id"]?.Value;
                string classAttr = pathNode.Attributes["class"]?.Value;

                if (string.IsNullOrEmpty(d)) continue;

                Vector2[] points = ParsePathData(d);
                if (points == null || points.Length < 2) continue;

                string type = classAttr ?? id ?? "";

                if (type.Contains("wall") || type.Contains("Wall"))
                {
                    data.Walls.Add(points);
                }
                else if (type.Contains("room") || type.Contains("Room"))
                {
                    Room room = new Room
                    {
                        Id = id,
                        Name = ExtractRoomName(pathNode, nsmgr),
                        Boundary = points,
                        Center = CalculateCenter(points)
                    };
                    data.Rooms.Add(room);
                }
                else
                {
                    data.Paths.Add(points);
                }
            }

            XmlNodeList rectNodes = root.SelectNodes("//svg:rect", nsmgr);
            foreach (XmlNode rectNode in rectNodes)
            {
                string id = rectNode.Attributes["id"]?.Value;
                string classAttr = rectNode.Attributes["class"]?.Value;

                float x = float.Parse(rectNode.Attributes["x"]?.Value ?? "0");
                float y = float.Parse(rectNode.Attributes["y"]?.Value ?? "0");
                float w = float.Parse(rectNode.Attributes["width"]?.Value ?? "0");
                float h = float.Parse(rectNode.Attributes["height"]?.Value ?? "0");

                Vector2[] points = new Vector2[]
                {
                    new Vector2(x, y),
                    new Vector2(x + w, y),
                    new Vector2(x + w, y + h),
                    new Vector2(x, y + h),
                    new Vector2(x, y)
                };

                string type = classAttr ?? id ?? "";

                if (type.Contains("wall") || type.Contains("Wall"))
                {
                    data.Walls.Add(points);
                }
                else if (type.Contains("room") || type.Contains("Room"))
                {
                    Room room = new Room
                    {
                        Id = id,
                        Name = ExtractRoomName(rectNode, nsmgr),
                        Boundary = points,
                        Center = new Vector2(x + w / 2, y + h / 2)
                    };
                    data.Rooms.Add(room);
                }
                else
                {
                    data.Paths.Add(points);
                }
            }

            XmlNodeList polygonNodes = root.SelectNodes("//svg:polygon", nsmgr);
            foreach (XmlNode polygonNode in polygonNodes)
            {
                string pointsStr = polygonNode.Attributes["points"]?.Value;
                string id = polygonNode.Attributes["id"]?.Value;
                string classAttr = polygonNode.Attributes["class"]?.Value;

                if (string.IsNullOrEmpty(pointsStr)) continue;

                Vector2[] points = ParsePointsString(pointsStr);
                if (points == null || points.Length < 2) continue;

                string type = classAttr ?? id ?? "";

                if (type.Contains("wall") || type.Contains("Wall"))
                {
                    data.Walls.Add(points);
                }
                else if (type.Contains("room") || type.Contains("Room"))
                {
                    Room room = new Room
                    {
                        Id = id,
                        Name = ExtractRoomName(polygonNode, nsmgr),
                        Boundary = points,
                        Center = CalculateCenter(points)
                    };
                    data.Rooms.Add(room);
                }
                else
                {
                    data.Paths.Add(points);
                }
            }

            CalculateMapBounds(data);
            return data;
        }

        private Vector2[] ParsePathData(string d)
        {
            List<Vector2> points = new List<Vector2>();
            string[] commands = d.Split(new char[] { 'M', 'L', 'C', 'Q', 'Z', 'm', 'l', 'c', 'q', 'z' }, StringSplitOptions.RemoveEmptyEntries);

            Vector2 currentPoint = Vector2.zero;
            Vector2 startPoint = Vector2.zero;
            char lastCommand = 'M';

            int i = 0;
            while (i < d.Length)
            {
                char c = d[i];

                if (char.IsLetter(c))
                {
                    lastCommand = c;
                    i++;
                }

                if (i >= d.Length) break;

                string numStr = "";
                while (i < d.Length && !char.IsLetter(d[i]))
                {
                    numStr += d[i];
                    i++;
                }

                if (string.IsNullOrWhiteSpace(numStr)) continue;

                string[] coords = numStr.Split(new char[] { ' ', ',', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

                if (coords.Length >= 2)
                {
                    float x = float.Parse(coords[0]) * SCALE_FACTOR;
                    float y = float.Parse(coords[1]) * SCALE_FACTOR;

                    switch (char.ToUpper(lastCommand))
                    {
                        case 'M':
                            currentPoint = new Vector2(x, y);
                            startPoint = currentPoint;
                            points.Add(currentPoint);
                            lastCommand = 'L';
                            break;

                        case 'L':
                            currentPoint = new Vector2(x, y);
                            points.Add(currentPoint);
                            break;

                        case 'C':
                            if (coords.Length >= 6)
                            {
                                float x2 = float.Parse(coords[2]) * SCALE_FACTOR;
                                float y2 = float.Parse(coords[3]) * SCALE_FACTOR;
                                float x3 = float.Parse(coords[4]) * SCALE_FACTOR;
                                float y3 = float.Parse(coords[5]) * SCALE_FACTOR;
                                Vector2 endPoint = new Vector2(x3, y3);
                                Vector2[] curvePoints = GenerateBezierPoints(currentPoint, new Vector2(x, y), new Vector2(x2, y2), endPoint, 10);
                                points.AddRange(curvePoints);
                                currentPoint = endPoint;
                            }
                            break;

                        case 'Q':
                            if (coords.Length >= 4)
                            {
                                float x2 = float.Parse(coords[2]) * SCALE_FACTOR;
                                float y2 = float.Parse(coords[3]) * SCALE_FACTOR;
                                Vector2 endPoint = new Vector2(x2, y2);
                                Vector2[] curvePoints = GenerateQuadraticBezierPoints(currentPoint, new Vector2(x, y), endPoint, 10);
                                points.AddRange(curvePoints);
                                currentPoint = endPoint;
                            }
                            break;

                        case 'Z':
                            points.Add(startPoint);
                            currentPoint = startPoint;
                            break;
                    }
                }
            }

            return points.ToArray();
        }

        private Vector2[] ParsePointsString(string pointsStr)
        {
            List<Vector2> points = new List<Vector2>();
            string[] pairs = pointsStr.Split(new char[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string pair in pairs)
            {
                string[] coords = pair.Split(',');
                if (coords.Length >= 2)
                {
                    float x = float.Parse(coords[0]) * SCALE_FACTOR;
                    float y = float.Parse(coords[1]) * SCALE_FACTOR;
                    points.Add(new Vector2(x, y));
                }
            }

            return points.ToArray();
        }

        private Vector2[] GenerateBezierPoints(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, int segments)
        {
            Vector2[] points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float t2 = t * t;
                float t3 = t2 * t;
                float mt = 1 - t;
                float mt2 = mt * mt;
                float mt3 = mt2 * mt;

                float x = mt3 * p0.x + 3 * mt2 * t * p1.x + 3 * mt * t2 * p2.x + t3 * p3.x;
                float y = mt3 * p0.y + 3 * mt2 * t * p1.y + 3 * mt * t2 * p2.y + t3 * p3.y;

                points[i] = new Vector2(x, y);
            }
            return points;
        }

        private Vector2[] GenerateQuadraticBezierPoints(Vector2 p0, Vector2 p1, Vector2 p2, int segments)
        {
            Vector2[] points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float t2 = t * t;
                float mt = 1 - t;
                float mt2 = mt * mt;

                float x = mt2 * p0.x + 2 * mt * t * p1.x + t2 * p2.x;
                float y = mt2 * p0.y + 2 * mt * t * p1.y + t2 * p2.y;

                points[i] = new Vector2(x, y);
            }
            return points;
        }

        private string ExtractRoomName(XmlNode node, XmlNamespaceManager nsmgr)
        {
            XmlNode titleNode = node.SelectSingleNode("svg:title", nsmgr);
            if (titleNode != null && !string.IsNullOrEmpty(titleNode.InnerText))
                return titleNode.InnerText;

            string id = node.Attributes["id"]?.Value;
            return id ?? "Unknown";
        }

        private Vector2 CalculateCenter(Vector2[] points)
        {
            if (points == null || points.Length == 0) return Vector2.zero;

            Vector2 sum = Vector2.zero;
            foreach (Vector2 p in points)
                sum += p;

            return sum / points.Length;
        }

        private void CalculateMapBounds(SVGData data)
        {
            data.MapMin = new Vector2(float.MaxValue, float.MaxValue);
            data.MapMax = new Vector2(float.MinValue, float.MinValue);

            void UpdateBounds(Vector2[] points)
            {
                foreach (Vector2 p in points)
                {
                    data.MapMin = Vector2.Min(data.MapMin, p);
                    data.MapMax = Vector2.Max(data.MapMax, p);
                }
            }

            foreach (var path in data.Paths) UpdateBounds(path);
            foreach (var wall in data.Walls) UpdateBounds(wall);
            foreach (var room in data.Rooms) UpdateBounds(room.Boundary);

            data.Width *= SCALE_FACTOR;
            data.Height *= SCALE_FACTOR;
        }
    }
}
