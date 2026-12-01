using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
public sealed class LakeReflection : MonoBehaviour
{
    [SerializeField] Camera source;
    [SerializeField] Renderer water;
    [System.NonSerialized] Camera reflectionCamera;
    [System.NonSerialized] RenderTexture reflectionTexture;
    [System.NonSerialized] MaterialPropertyBlock reflectionProperties;

    public void Configure(Camera playerCamera, Renderer waterRenderer)
    {
        source = playerCamera;
        water = waterRenderer;
    }

    void LateUpdate()
    {
        if (!source || !water) return;
        if (!reflectionCamera)
        {
            var cameraObject = new GameObject("湖面倒影相機") { hideFlags = HideFlags.DontSave };
            cameraObject.transform.SetParent(transform, false);
            reflectionCamera = cameraObject.AddComponent<Camera>();
            reflectionCamera.enabled = false;
            reflectionProperties = new MaterialPropertyBlock();
        }

        int width = Mathf.Clamp(source.pixelWidth / 2, 64, 640);
        int height = Mathf.Max(64, Mathf.RoundToInt(width / source.aspect));
        if (!reflectionTexture || reflectionTexture.width != width || reflectionTexture.height != height)
        {
            ReleaseTexture();
            reflectionTexture = new RenderTexture(width, height, 24)
            {
                name = "湖面倒影",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        reflectionCamera.CopyFrom(source);
        reflectionCamera.enabled = false;
        float surface = water.transform.position.y;
        Vector3 eye = source.transform.position;
        eye.y = 2 * surface - eye.y;
        Vector3 forward = Vector3.Reflect(source.transform.forward, Vector3.up);
        Vector3 up = -Vector3.Reflect(source.transform.up, Vector3.up);
        reflectionCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(forward, up));
        reflectionCamera.projectionMatrix = source.projectionMatrix;

        Matrix4x4 worldToCamera = reflectionCamera.worldToCameraMatrix;
        Vector3 normal = worldToCamera.MultiplyVector(Vector3.up);
        Vector3 point = worldToCamera.MultiplyPoint(new Vector3(0, surface + .025f, 0));
        var clipPlane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(point, normal));
        reflectionCamera.projectionMatrix = reflectionCamera.CalculateObliqueMatrix(clipPlane);

        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = reflectionTexture };
        if (!RenderPipeline.SupportsRenderRequest(reflectionCamera, request)) return;

        water.forceRenderingOff = true;
        try
        {
            RenderPipeline.SubmitRenderRequest(reflectionCamera, request);
        }
        finally
        {
            water.forceRenderingOff = false;
        }

        reflectionProperties.SetTexture("_LakeReflection", reflectionTexture);
        reflectionProperties.SetMatrix("_LakeReflectionVP",
            GL.GetGPUProjectionMatrix(reflectionCamera.projectionMatrix, true) * worldToCamera);
        reflectionProperties.SetFloat("_LakeReflectionReady", 1);
        water.SetPropertyBlock(reflectionProperties);
    }

    void OnDisable()
    {
        if (water) water.SetPropertyBlock(null);
        ReleaseTexture();
        if (reflectionCamera) Destroy(reflectionCamera.gameObject);
        reflectionCamera = null;
    }

    void ReleaseTexture()
    {
        if (!reflectionTexture) return;
        reflectionTexture.Release();
        Destroy(reflectionTexture);
        reflectionTexture = null;
    }
}
