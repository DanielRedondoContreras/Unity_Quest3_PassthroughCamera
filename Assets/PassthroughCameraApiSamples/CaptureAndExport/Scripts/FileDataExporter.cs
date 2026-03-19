// Copyright (c) Meta Platforms, Inc. and affiliates.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Exports captured stereo frames to disk for offline processing.
///
    /// File layout (relative to Application.persistentDataPath):
    /// ExportedData/
    ///   session_yyyyMMdd_HHmmss/
    ///     frame_000001/
    ///       left.png
    ///       right.png
    ///       metadata.json
    /// </summary>
public class FileDataExporter : MonoBehaviour, CameraCapture.IDataExporter
{
    private static readonly JsonSerializerSettings s_metadataJsonSettings = new()
    {
        Culture = CultureInfo.InvariantCulture,
        NullValueHandling = NullValueHandling.Include
    };

    [Tooltip("Maximum number of frames to export per Update.")]
    [SerializeField] private int m_maxExportsPerFrame = 1;

    [Tooltip("Maximum number of queued frames before dropping the oldest.")]
    [SerializeField] private int m_maxQueuedFrames = 300;

    [Header("Pose Reference Space")]
    [Tooltip("Preferred tracking-space transform used as the shared origin for camera and controller poses.")]
    [SerializeField] private Transform m_trackingSpace;
    [Tooltip("Fallback rig root used when TrackingSpace is unavailable.")]
    [SerializeField] private Transform m_rigRootFallback;

    [Header("Controller Sources")]
    [Tooltip("Optional left controller anchor. If not assigned, tries to resolve LeftControllerAnchor in scene.")]
    [SerializeField] private Transform m_leftControllerAnchor;
    [Tooltip("Optional right controller anchor. If not assigned, tries to resolve RightControllerAnchor in scene.")]
    [SerializeField] private Transform m_rightControllerAnchor;

    public bool EnableExport { get; set; } = false;
    public int ExportedFrameCount { get; private set; } = 0;

    private readonly Queue<QueuedFrame> m_pendingFrames = new();
    private int m_frameIndex;
    private string m_rootDirectory;
    private string m_sessionDirectory;
    private float m_nextQueueWarningTime;

    private Texture2D m_leftReadback;
    private Texture2D m_rightReadback;
    private Transform m_poseReferenceSpace;
    private bool m_poseReferenceLogged;

    private void Awake()
    {
        m_rootDirectory = Path.Combine(Application.persistentDataPath, "ExportedData");
        Directory.CreateDirectory(m_rootDirectory);
        var sessionName = $"session_{DateTime.Now:yyyyMMdd_HHmmss}";
        m_sessionDirectory = Path.Combine(m_rootDirectory, sessionName);
        Directory.CreateDirectory(m_sessionDirectory);

        ResolvePoseReferences();
    }

    private void ResolvePoseReferences()
    {
        if (m_trackingSpace == null)
        {
            m_trackingSpace = FindSceneTransform("TrackingSpace");
        }

        if (m_leftControllerAnchor == null)
        {
            m_leftControllerAnchor = FindSceneTransform("LeftControllerAnchor");
        }

        if (m_rightControllerAnchor == null)
        {
            m_rightControllerAnchor = FindSceneTransform("RightControllerAnchor");
        }

        if (m_rigRootFallback == null)
        {
            if (m_trackingSpace != null)
            {
                m_rigRootFallback = m_trackingSpace.root;
            }
            else if (m_leftControllerAnchor != null)
            {
                m_rigRootFallback = m_leftControllerAnchor.root;
            }
            else if (m_rightControllerAnchor != null)
            {
                m_rigRootFallback = m_rightControllerAnchor.root;
            }
            else
            {
                var centerEyeAnchor = FindSceneTransform("CenterEyeAnchor");
                if (centerEyeAnchor != null)
                {
                    m_rigRootFallback = centerEyeAnchor.root;
                }
            }
        }

        m_poseReferenceSpace = m_trackingSpace != null ? m_trackingSpace : m_rigRootFallback;

        if (!m_poseReferenceLogged)
        {
            if (m_trackingSpace != null)
            {
                Debug.Log($"FileDataExporter pose reference space: TrackingSpace '{m_trackingSpace.name}'.");
            }
            else if (m_rigRootFallback != null)
            {
                Debug.LogWarning($"FileDataExporter TrackingSpace unavailable; using rig root '{m_rigRootFallback.name}' as reference space.");
            }
            else
            {
                Debug.LogWarning("FileDataExporter could not resolve TrackingSpace or rig root; exporting poses in world space.");
            }

            m_poseReferenceLogged = true;
        }
    }

    private void EnsurePoseReferences()
    {
        if (m_poseReferenceSpace == null || m_leftControllerAnchor == null || m_rightControllerAnchor == null)
        {
            ResolvePoseReferences();
        }
    }

    private static Transform FindSceneTransform(string transformName)
    {
        var transforms = Resources.FindObjectsOfTypeAll<Transform>();
        foreach (var candidate in transforms)
        {
            if (!candidate.gameObject.scene.IsValid())
            {
                continue;
            }

            if (candidate.name == transformName)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// Queue a frame for export. The actual disk write happens incrementally in Update
    /// to avoid long blocking operations on the main thread.
    /// </summary>
    public void ExportFrame(CameraCapture.CameraFrameData frameData)
    {
        if (!EnableExport) return;
        if (m_pendingFrames.Count >= m_maxQueuedFrames)
        {
            m_pendingFrames.Dequeue();
            if (Time.unscaledTime >= m_nextQueueWarningTime)
            {
                Debug.LogWarning("FileDataExporter queue is full; dropping oldest frame.");
                m_nextQueueWarningTime = Time.unscaledTime + 1f;
            }
        }

        m_pendingFrames.Enqueue(new QueuedFrame(frameData, m_frameIndex++));
    }

    private void Update()
    {
        if (!EnableExport) return;

        var exportsThisFrame = 0;
        while (m_pendingFrames.Count > 0 && exportsThisFrame < m_maxExportsPerFrame)
        {
            var queued = m_pendingFrames.Dequeue();
            ExportQueuedFrame(queued);
            exportsThisFrame++;
        }
    }

    private void ExportQueuedFrame(QueuedFrame queued)
    {
        EnsurePoseReferences();

        var frameFolderName = $"frame_{queued.FrameIndex:D6}";
        var frameFolderPath = Path.Combine(m_sessionDirectory, frameFolderName);
        Directory.CreateDirectory(frameFolderPath);

        var leftPath = Path.Combine(frameFolderPath, "left.png");
        var rightPath = Path.Combine(frameFolderPath, "right.png");
        var metadataPath = Path.Combine(frameFolderPath, "metadata.json");

        try
        {
            if (queued.FrameData.LeftTexture != null)
            {
                var leftBytes = EncodeTextureToPng(queued.FrameData.LeftTexture, ref m_leftReadback);
                if (leftBytes != null)
                {
                    File.WriteAllBytes(leftPath, leftBytes);
                }
            }

            if (queued.FrameData.RightTexture != null)
            {
                var rightBytes = EncodeTextureToPng(queued.FrameData.RightTexture, ref m_rightReadback);
                if (rightBytes != null)
                {
                    File.WriteAllBytes(rightPath, rightBytes);
                }
            }

            var metadata = new FrameMetadata(
                queued,
                m_poseReferenceSpace,
                m_leftControllerAnchor,
                m_rightControllerAnchor);
            var json = BuildMetadataJson(metadata);
            File.WriteAllText(metadataPath, json);
            ExportedFrameCount++;
        }
        catch (Exception ex)
        {
            Debug.LogError($"FileDataExporter failed to write frame {queued.FrameIndex}: {ex.Message}");
        }
    }

    private static byte[] EncodeTextureToPng(Texture source, ref Texture2D readbackTexture)
    {
        if (source == null)
        {
            return null;
        }

        var width = source.width;
        var height = source.height;

        if (width <= 0 || height <= 0)
        {
            return null;
        }

        if (readbackTexture == null || readbackTexture.width != width || readbackTexture.height != height)
        {
            readbackTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        }

        var renderTexture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        try
        {
            Graphics.Blit(source, renderTexture);
            RenderTexture.active = renderTexture;
            readbackTexture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readbackTexture.Apply();
            return readbackTexture.EncodeToPNG();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(renderTexture);
        }
    }

    [Serializable]
    private struct JsonVec3
    {
        public float x;
        public float y;
        public float z;

        public JsonVec3(Vector3 value)
        {
            x = value.x;
            y = value.y;
            z = value.z;
        }
    }

    [Serializable]
    private struct JsonQuat
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public JsonQuat(Quaternion value)
        {
            x = value.x;
            y = value.y;
            z = value.z;
            w = value.w;
        }
    }

    [Serializable]
    private sealed class JsonPose
    {
        public JsonVec3 Position;
        public JsonQuat Rotation;

        public JsonPose(Vector3 position, Quaternion rotation)
        {
            Position = new JsonVec3(position);
            Rotation = new JsonQuat(rotation);
        }
    }

    [Serializable]
    private struct FrameMetadata
    {
        public int FrameIndex;
        public double TimestampSeconds;
        public JsonPose CameraPoseLeft;
        public JsonPose CameraPoseRight;
        public JsonPose ControllerPoseLeft;
        public JsonPose ControllerPoseRight;
        public int LeftTextureWidth;
        public int LeftTextureHeight;
        public int RightTextureWidth;
        public int RightTextureHeight;
        public double? LeftTimestampSeconds;
        public double? RightTimestampSeconds;
        public CameraCapture.IntrinsicsExport LeftIntrinsics;
        public CameraCapture.IntrinsicsExport RightIntrinsics;

        public FrameMetadata(
            QueuedFrame queued,
            Transform referenceSpace,
            Transform leftControllerAnchor,
            Transform rightControllerAnchor)
        {
            FrameIndex = queued.FrameIndex;
            TimestampSeconds = queued.FrameData.FrameTimestampSeconds;

            var leftCameraPose = ToLocalPose(
                referenceSpace,
                queued.FrameData.LeftPose.position,
                queued.FrameData.LeftPose.rotation);
            var rightCameraPose = ToLocalPose(
                referenceSpace,
                queued.FrameData.RightPose.position,
                queued.FrameData.RightPose.rotation);

            CameraPoseLeft = leftCameraPose;
            CameraPoseRight = rightCameraPose;
            ControllerPoseLeft = BuildControllerPose(referenceSpace, leftControllerAnchor, XRNode.LeftHand);
            ControllerPoseRight = BuildControllerPose(referenceSpace, rightControllerAnchor, XRNode.RightHand);

            LeftTextureWidth = queued.FrameData.LeftTexture != null ? queued.FrameData.LeftTexture.width : 0;
            LeftTextureHeight = queued.FrameData.LeftTexture != null ? queued.FrameData.LeftTexture.height : 0;
            RightTextureWidth = queued.FrameData.RightTexture != null ? queued.FrameData.RightTexture.width : 0;
            RightTextureHeight = queued.FrameData.RightTexture != null ? queued.FrameData.RightTexture.height : 0;
            LeftTimestampSeconds = queued.FrameData.LeftTimestampSeconds;
            RightTimestampSeconds = queued.FrameData.RightTimestampSeconds;
            LeftIntrinsics = queued.FrameData.LeftIntrinsics;
            RightIntrinsics = queued.FrameData.RightIntrinsics;
        }
    }

    private static string BuildMetadataJson(FrameMetadata metadata)
    {
        return JsonConvert.SerializeObject(metadata, Formatting.Indented, s_metadataJsonSettings);
    }

    private static JsonPose ToLocalPose(Transform trackingSpace, Vector3 worldPos, Quaternion worldRot)
    {
        if (trackingSpace == null)
        {
            return new JsonPose(worldPos, worldRot);
        }

        var localPosition = trackingSpace.InverseTransformPoint(worldPos);
        var localRotation = Quaternion.Inverse(trackingSpace.rotation) * worldRot;
        return new JsonPose(localPosition, localRotation);
    }

    private static JsonPose ToLocalPose(Transform trackingSpace, Transform source)
    {
        if (source == null)
        {
            return null;
        }

        return ToLocalPose(trackingSpace, source.position, source.rotation);
    }

    private static JsonPose BuildControllerPose(Transform referenceSpace, Transform controllerAnchor, XRNode xrNode)
    {
        if (!TryGetTrackedState(xrNode, out var isTracked) || !isTracked)
        {
            return null;
        }

        if (controllerAnchor != null)
        {
            return ToLocalPose(referenceSpace, controllerAnchor);
        }

        if (TryGetXrWorldPose(referenceSpace, xrNode, out var worldPosition, out var worldRotation))
        {
            return ToLocalPose(referenceSpace, worldPosition, worldRotation);
        }

        return null;
    }

    private static bool TryGetTrackedState(XRNode xrNode, out bool isTracked)
    {
        var device = InputDevices.GetDeviceAtXRNode(xrNode);
        if (!device.isValid)
        {
            isTracked = false;
            return false;
        }

        if (device.TryGetFeatureValue(CommonUsages.isTracked, out isTracked))
        {
            return true;
        }

        var hasPosition = device.TryGetFeatureValue(CommonUsages.devicePosition, out _);
        var hasRotation = device.TryGetFeatureValue(CommonUsages.deviceRotation, out _);
        if (hasPosition && hasRotation)
        {
            isTracked = true;
            return true;
        }

        isTracked = false;
        return false;
    }

    private static bool TryGetXrWorldPose(
        Transform referenceSpace,
        XRNode xrNode,
        out Vector3 worldPosition,
        out Quaternion worldRotation)
    {
        worldPosition = default;
        worldRotation = default;

        var device = InputDevices.GetDeviceAtXRNode(xrNode);
        if (!device.isValid)
        {
            return false;
        }

        var hasPosition = device.TryGetFeatureValue(CommonUsages.devicePosition, out var nodePosition);
        var hasRotation = device.TryGetFeatureValue(CommonUsages.deviceRotation, out var nodeRotation);
        if (!hasPosition || !hasRotation)
        {
            return false;
        }

        if (referenceSpace != null)
        {
            worldPosition = referenceSpace.TransformPoint(nodePosition);
            worldRotation = referenceSpace.rotation * nodeRotation;
        }
        else
        {
            worldPosition = nodePosition;
            worldRotation = nodeRotation;
        }

        return true;
    }

    private readonly struct QueuedFrame
    {
        public QueuedFrame(CameraCapture.CameraFrameData frameData, int frameIndex)
        {
            FrameData = frameData;
            FrameIndex = frameIndex;
        }

        public CameraCapture.CameraFrameData FrameData { get; }
        public int FrameIndex { get; }
    }
}
