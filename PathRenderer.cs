using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ARIndoorNavigation
{
    public class PathRenderer : MonoBehaviour
    {
        public GameObject pathLinePrefab;
        public float lineWidth = 0.01f;
        public float lineHeight = 0.02f;
        public float pathAnimationSpeed = 2f;
        public Color startColor = new Color(0f, 0.8f, 1f, 1f);
        public Color endColor = new Color(1f, 0.4f, 0.2f, 1f);

        [Header("Height Adjustment")]
        [Tooltip("Enable dynamic ground following")]
        public bool enableGroundFollowing = true;

        [Tooltip("Smoothing speed for height transitions")]
        public float heightSmoothingSpeed = 5f;

        [Tooltip("Maximum height adjustment per frame")]
        public float maxHeightAdjustment = 0.1f;

        private GameObject currentPathLine;
        private LineRenderer lineRenderer;
        private Coroutine drawCoroutine;
        private Coroutine heightAdjustmentCoroutine;
        private List<Vector3> currentPathPoints;
        private List<Vector3> basePathPoints;
        private float currentDisplayHeight;
        private float targetDisplayHeight;
        private float baseLineHeight;
        private GameObject startMarker;
        private GameObject endMarker;

        public void DrawPath(List<Vector3> pathPoints)
        {
            ClearPath();

            if (pathPoints == null || pathPoints.Count < 2)
            {
                Debug.LogWarning("Path points are null or insufficient");
                return;
            }

            basePathPoints = new List<Vector3>(pathPoints);
            currentPathPoints = new List<Vector3>(pathPoints);
            currentDisplayHeight = lineHeight;
            targetDisplayHeight = lineHeight;
            baseLineHeight = lineHeight;

            CreateLineRenderer();

            if (drawCoroutine != null)
                StopCoroutine(drawCoroutine);

            drawCoroutine = StartCoroutine(AnimatePathDrawing(currentPathPoints));
        }

        public void ClearPath()
        {
            if (drawCoroutine != null)
            {
                StopCoroutine(drawCoroutine);
                drawCoroutine = null;
            }

            if (heightAdjustmentCoroutine != null)
            {
                StopCoroutine(heightAdjustmentCoroutine);
                heightAdjustmentCoroutine = null;
            }

            if (currentPathLine != null)
            {
                Destroy(currentPathLine);
                currentPathLine = null;
            }

            if (startMarker != null)
            {
                Destroy(startMarker);
                startMarker = null;
            }

            if (endMarker != null)
            {
                Destroy(endMarker);
                endMarker = null;
            }

            lineRenderer = null;
            currentPathPoints = null;
            basePathPoints = null;
        }

        private void CreateLineRenderer()
        {
            if (pathLinePrefab != null)
            {
                currentPathLine = Instantiate(pathLinePrefab, transform);
                lineRenderer = currentPathLine.GetComponent<LineRenderer>();

                if (lineRenderer == null)
                    lineRenderer = currentPathLine.AddComponent<LineRenderer>();
            }
            else
            {
                currentPathLine = new GameObject("PathLine");
                currentPathLine.transform.SetParent(transform, false);
                lineRenderer = currentPathLine.AddComponent<LineRenderer>();
            }

            lineRenderer.useWorldSpace = true;
            lineRenderer.loop = false;
            lineRenderer.widthMultiplier = lineWidth;

            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
            lineRenderer.colorGradient = gradient;

            lineRenderer.numCornerVertices = 5;
            lineRenderer.numCapVertices = 5;

            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;
            lineRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;

            Material lineMaterial = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.material = lineMaterial;
        }

        private IEnumerator AnimatePathDrawing(List<Vector3> pathPoints)
        {
            lineRenderer.positionCount = pathPoints.Count;

            for (int i = 0; i < pathPoints.Count; i++)
            {
                lineRenderer.SetPosition(i, pathPoints[i] + Vector3.up * currentDisplayHeight);
            }

            float totalLength = CalculatePathLength(pathPoints);
            float currentLength = 0f;
            float drawSpeed = pathAnimationSpeed;

            lineRenderer.widthMultiplier = 0f;

            while (currentLength < totalLength)
            {
                currentLength += drawSpeed * Time.deltaTime;
                float progress = Mathf.Clamp01(currentLength / totalLength);
                lineRenderer.widthMultiplier = lineWidth * progress;

                yield return null;
            }

            lineRenderer.widthMultiplier = lineWidth;
            drawCoroutine = null;

            AddPathMarkers(pathPoints);

            if (enableGroundFollowing)
            {
                heightAdjustmentCoroutine = StartCoroutine(ContinuousHeightAdjustment());
            }
        }

        private IEnumerator ContinuousHeightAdjustment()
        {
            while (true)
            {
                if (lineRenderer != null && basePathPoints != null && basePathPoints.Count > 0)
                {
                    float heightDiff = targetDisplayHeight - currentDisplayHeight;

                    if (Mathf.Abs(heightDiff) > 0.001f)
                    {
                        float adjustment = Mathf.Clamp(
                            heightDiff * heightSmoothingSpeed * Time.deltaTime,
                            -maxHeightAdjustment * Time.deltaTime,
                            maxHeightAdjustment * Time.deltaTime
                        );

                        currentDisplayHeight += adjustment;

                        for (int i = 0; i < basePathPoints.Count; i++)
                        {
                            currentPathPoints[i] = new Vector3(
                                basePathPoints[i].x,
                                basePathPoints[i].y,
                                basePathPoints[i].z
                            );

                            lineRenderer.SetPosition(i, currentPathPoints[i] + Vector3.up * currentDisplayHeight);
                        }

                        UpdateMarkersHeight();
                    }
                }

                yield return null;
            }
        }

        private float CalculatePathLength(List<Vector3> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                length += Vector3.Distance(points[i - 1], points[i]);
            }
            return length;
        }

        private void AddPathMarkers(List<Vector3> pathPoints)
        {
            if (pathPoints == null || pathPoints.Count == 0)
                return;

            startMarker = CreateMarker("StartMarker", pathPoints[0], startColor);
            endMarker = CreateMarker("EndMarker", pathPoints[pathPoints.Count - 1], endMarker);
        }

        private GameObject CreateMarker(string name, Vector3 position, Color color)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = name;
            marker.transform.position = position + Vector3.up * currentDisplayHeight;
            marker.transform.localScale = Vector3.one * lineWidth * 3f;

            Renderer renderer = marker.GetComponent<Renderer>();
            if (renderer != null)
            {
                Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.color = color;
                mat.SetFloat("_Smoothness", 0.8f);
                renderer.material = mat;
            }

            Collider col = marker.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            return marker;
        }

        private void UpdateMarkersHeight()
        {
            if (startMarker != null && basePathPoints != null && basePathPoints.Count > 0)
            {
                startMarker.transform.position = basePathPoints[0] + Vector3.up * currentDisplayHeight;
            }

            if (endMarker != null && basePathPoints != null && basePathPoints.Count > 1)
            {
                endMarker.transform.position = basePathPoints[basePathPoints.Count - 1] + Vector3.up * currentDisplayHeight;
            }
        }

        public void SetTargetHeight(float newHeight)
        {
            targetDisplayHeight = newHeight;
        }

        public void UpdatePathHeight(float newHeight)
        {
            lineHeight = newHeight;
            targetDisplayHeight = newHeight;

            if (currentPathPoints != null && lineRenderer != null)
            {
                for (int i = 0; i < currentPathPoints.Count; i++)
                {
                    lineRenderer.SetPosition(i, currentPathPoints[i] + Vector3.up * lineHeight);
                }

                UpdateMarkersHeight();
            }
        }

        public void AdjustPathToGroundHeight(float groundHeight)
        {
            if (!enableGroundFollowing) return;

            targetDisplayHeight = groundHeight + baseLineHeight;
        }

        public void SetPathVisible(bool visible)
        {
            if (lineRenderer != null)
            {
                lineRenderer.enabled = visible;
            }

            if (startMarker != null)
                startMarker.SetActive(visible);
            if (endMarker != null)
                endMarker.SetActive(visible);
        }

        public bool IsPathVisible()
        {
            return lineRenderer != null && lineRenderer.enabled;
        }

        public List<Vector3> GetCurrentPath()
        {
            return currentPathPoints;
        }
    }
}
