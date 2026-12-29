using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace StrangeTheory.EditorTools
{
    /// <summary>
    /// Built-in, dependency-free importer for binary glTF (.glb) files.
    ///
    /// Why does this exist? Importing the house (.glb) normally needs the
    /// glTFast package from Unity's package registry (packages.unity.com).
    /// On networks where that registry is blocked/forbidden, the package
    /// cannot be downloaded and the project fails to resolve. This importer
    /// lives inside the project instead, uses only built-in Unity APIs,
    /// and needs no downloads at all.
    ///
    /// Supported (everything the Strange Theory house .glb uses):
    ///   - static triangle meshes (POSITION / NORMAL / TEXCOORD_0 / COLOR_0)
    ///   - node hierarchy with translation / rotation / scale (and matrix)
    ///   - embedded PNG/JPEG images (bufferView images)
    ///   - PBR materials: baseColor + factor, metallic/roughness(+texture),
    ///     normal texture, emissive, alphaMode MASK/BLEND, double-sided
    /// Not supported (logs a warning, import continues):
    ///   - skinning, animations, cameras, lights attached to the glTF
    ///   - external (uri) textures/images and .gltf (non-binary) files
    ///   - advanced material extensions (clearcoat, sheen, specular, ...)
    /// glTF is right-handed, Unity is left-handed: positions/normals are
    /// mirrored on Z, triangle winding is flipped, and node rotations are
    /// converted accordingly.
    /// </summary>
    [ScriptedImporter(2, "glb")]
    public class StrangeTheoryGlbImporter : ScriptedImporter
    {
        private Dictionary<string, object> _root;
        private byte[] _bin;

        private List<object> _scenes = new List<object>();
        private List<object> _nodes = new List<object>();
        private List<object> _meshes = new List<object>();
        private List<object> _materials = new List<object>();
        private List<object> _textures = new List<object>();
        private List<object> _images = new List<object>();
        private List<object> _accessors = new List<object>();
        private List<object> _bufferViews = new List<object>();

        private Texture2D[] _imageTextureCache;
        private Material[] _materialCache;
        private readonly Dictionary<int, Texture2D> _metallicGlossCache = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Color> _materialVertexTint = new Dictionary<int, Color>();
        private string _assetPath;
        private Material _fallbackMaterial;

        private readonly List<Mesh> _createdMeshes = new List<Mesh>();
        private readonly List<Material> _createdMaterials = new List<Material>();
        private readonly List<Texture2D> _createdTextures = new List<Texture2D>();
        private readonly List<GameObject> _createdGameObjects = new List<GameObject>();

        private bool _warnedExternalImages;
        private bool _warnedTangentFailure;
        private int _texturesLoaded;
        private int _texturesFailed;

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string assetPath = AssetDatabase.GetAssetPath(this);
            _assetPath = assetPath;

            ParseGlb(assetPath);

            if (_nodes.Count == 0 && _meshes.Count == 0)
            {
                throw new InvalidDataException("No nodes or meshes found in '" + assetPath + "'.");
            }
            if (GetList(_root, "skins").Count > 0 || GetList(_root, "animations").Count > 0)
            {
                Debug.LogWarning("[Strange Theory GLB] '" + assetPath + "' contains skinned meshes and/or animations. " +
                                 "The built-in importer only imports the static meshes; skinning/animation are skipped.");
            }

            PrecomputeVertexColorAverages();

            GameObject rootObject = BuildScene();

            for (int i = 0; i < _createdTextures.Count; i++)
            {
                ctx.AddObjectToAsset("texture_" + i.ToString(CultureInfo.InvariantCulture), _createdTextures[i]);
            }
            for (int i = 0; i < _createdMaterials.Count; i++)
            {
                ctx.AddObjectToAsset("material_" + i.ToString(CultureInfo.InvariantCulture), _createdMaterials[i]);
            }
            for (int i = 0; i < _createdMeshes.Count; i++)
            {
                ctx.AddObjectToAsset("mesh_" + i.ToString(CultureInfo.InvariantCulture), _createdMeshes[i]);
            }
            for (int i = 0; i < _createdGameObjects.Count; i++)
            {
                ctx.AddObjectToAsset("node_" + i.ToString(CultureInfo.InvariantCulture), _createdGameObjects[i]);
            }

            ctx.SetMainObject(rootObject);
            Debug.Log("[Strange Theory GLB] Imported '" + assetPath + "': " + _createdMeshes.Count + " meshes, " +
                      _createdMaterials.Count + " materials, " + _createdGameObjects.Count + " nodes, " +
                      _texturesLoaded + " textures loaded, " + _texturesFailed + " failed.");
        }

        // ------------------------------------------------------------------
        // GLB container parsing
        // ------------------------------------------------------------------

        private void ParseGlb(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 20)
            {
                throw new InvalidDataException("File is too small to be a GLB: " + path);
            }

            uint magic = BitConverter.ToUInt32(bytes, 0);
            if (magic != 0x46546C67) // "glTF"
            {
                throw new InvalidDataException("Missing 'glTF' magic header: " + path);
            }

            uint version = BitConverter.ToUInt32(bytes, 4);
            if (version != 2)
            {
                throw new InvalidDataException("Only GLB version 2 is supported (found " + version + "): " + path);
            }

            string jsonText = null;
            byte[] binaryChunk = null;

            int offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                int chunkLength = (int)BitConverter.ToUInt32(bytes, offset);
                uint chunkType = BitConverter.ToUInt32(bytes, offset + 4);
                offset += 8;
                if (chunkLength < 0 || offset + chunkLength > bytes.Length)
                {
                    chunkLength = bytes.Length - offset;
                }

                if (chunkType == 0x4E4F534A) // "JSON"
                {
                    jsonText = Encoding.UTF8.GetString(bytes, offset, chunkLength);
                }
                else if (chunkType == 0x004E4942) // "BIN\0"
                {
                    binaryChunk = new byte[chunkLength];
                    Array.Copy(bytes, offset, binaryChunk, 0, chunkLength);
                }

                offset += chunkLength;
            }

            if (jsonText == null)
            {
                throw new InvalidDataException("No JSON chunk found in GLB: " + path);
            }

            object parsed = MiniJson.Parse(jsonText.TrimEnd('\0', ' '));
            _root = parsed as Dictionary<string, object>;
            if (_root == null)
            {
                throw new InvalidDataException("Could not parse glTF JSON in: " + path);
            }

            _bin = binaryChunk != null ? binaryChunk : new byte[0];
            _scenes = GetList(_root, "scenes");
            _nodes = GetList(_root, "nodes");
            _meshes = GetList(_root, "meshes");
            _materials = GetList(_root, "materials");
            _textures = GetList(_root, "textures");
            _images = GetList(_root, "images");
            _accessors = GetList(_root, "accessors");
            _bufferViews = GetList(_root, "bufferViews");
            _imageTextureCache = new Texture2D[_images.Count];
            _materialCache = new Material[_materials.Count];
        }

        // ------------------------------------------------------------------
        // Scene building
        // ------------------------------------------------------------------

        private void PrecomputeVertexColorAverages()
        {
            Dictionary<int, Color> sums = new Dictionary<int, Color>();
            Dictionary<int, int> counts = new Dictionary<int, int>();

            foreach (object meshObject in _meshes)
            {
                Dictionary<string, object> meshDict = meshObject as Dictionary<string, object>;
                if (meshDict == null)
                {
                    continue;
                }

                foreach (object primitiveObject in GetList(meshDict, "primitives"))
                {
                    Dictionary<string, object> primitive = primitiveObject as Dictionary<string, object>;
                    if (primitive == null || !primitive.ContainsKey("material"))
                    {
                        continue;
                    }

                    Dictionary<string, object> attributes = GetDict(primitive, "attributes");
                    if (attributes == null || !attributes.ContainsKey("COLOR_0"))
                    {
                        continue;
                    }

                    List<Color> colors = ReadColors(GetInt(attributes, "COLOR_0", -1));
                    if (colors.Count == 0)
                    {
                        continue;
                    }

                    int materialIndex = GetInt(primitive, "material", -1);
                    float r = 0f;
                    float g = 0f;
                    float b = 0f;
                    float a = 0f;
                    foreach (Color color in colors)
                    {
                        r += color.r;
                        g += color.g;
                        b += color.b;
                        a += color.a;
                    }

                    Color existingSum;
                    sums.TryGetValue(materialIndex, out existingSum);
                    sums[materialIndex] = new Color(existingSum.r + r, existingSum.g + g, existingSum.b + b, existingSum.a + a);

                    int existingCount;
                    counts.TryGetValue(materialIndex, out existingCount);
                    counts[materialIndex] = existingCount + colors.Count;
                }
            }

            foreach (KeyValuePair<int, Color> entry in sums)
            {
                int count = counts[entry.Key];
                if (count > 0)
                {
                    _materialVertexTint[entry.Key] = new Color(
                        entry.Value.r / count, entry.Value.g / count, entry.Value.b / count, entry.Value.a / count);
                }
            }

            if (_materialVertexTint.Count > 0)
            {
                Debug.Log("[Strange Theory GLB] Baking average vertex-color tint into " + _materialVertexTint.Count + " material(s) (trees/foliage).");
            }
        }

        private GameObject BuildScene()
        {
            string sceneName = "GLBScene";
            int sceneIndex = GetInt(_root, "scene", 0);
            Dictionary<string, object> scene = GetDictAt(_scenes, sceneIndex);
            List<object> rootNodeIndices = scene != null ? GetList(scene, "nodes") : new List<object>();
            if (scene != null)
            {
                sceneName = GetString(scene, "name", sceneName);
                if (string.IsNullOrEmpty(sceneName))
                {
                    sceneName = "GLBScene";
                }
            }

            GameObject rootObject = new GameObject(sceneName);
            _createdGameObjects.Add(rootObject);

            foreach (object nodeIndexObject in rootNodeIndices)
            {
                int nodeIndex = (int)GetNumber(nodeIndexObject, -1);
                if (nodeIndex >= 0)
                {
                    BuildNode(nodeIndex, rootObject.transform);
                }
            }

            // Fallback if the scene lists no roots but nodes exist.
            if (rootNodeIndices.Count == 0 && _nodes.Count > 0)
            {
                for (int i = 0; i < _nodes.Count; i++)
                {
                    BuildNode(i, rootObject.transform);
                }
            }

            return rootObject;
        }

        private void BuildNode(int nodeIndex, Transform parent)
        {
            Dictionary<string, object> node = GetDictAt(_nodes, nodeIndex);
            if (node == null)
            {
                return;
            }

            string nodeName = GetString(node, "name", null);
            if (string.IsNullOrEmpty(nodeName))
            {
                nodeName = "Node_" + nodeIndex.ToString(CultureInfo.InvariantCulture);
            }

            GameObject gameObject = new GameObject(nodeName);
            _createdGameObjects.Add(gameObject);
            Transform nodeTransform = gameObject.transform;
            nodeTransform.SetParent(parent, false);

            ApplyNodeTransform(node, nodeTransform);

            if (node.ContainsKey("mesh"))
            {
                int meshIndex = GetInt(node, "mesh", -1);
                if (meshIndex >= 0)
                {
                    BuildMeshPrimitives(meshIndex, nodeName, nodeTransform);
                }
            }

            List<object> children = GetList(node, "children");
            foreach (object childObject in children)
            {
                int childIndex = (int)GetNumber(childObject, -1);
                if (childIndex >= 0)
                {
                    BuildNode(childIndex, nodeTransform);
                }
            }
        }

        private static void ApplyNodeTransform(Dictionary<string, object> node, Transform nodeTransform)
        {
            List<double> matrix = GetDoubleArray(node, "matrix");
            if (matrix != null && matrix.Count == 16)
            {
                // glTF matrices are column-major; Unity's constructor takes
                // the four column vectors. Converted into Unity space by
                // conjugating with the Z mirror: M' = S * M * S.
                Vector4 c0 = Column(matrix, 0);
                Vector4 c1 = Column(matrix, 1);
                Vector4 c2 = Column(matrix, 2);
                Vector4 c3 = Column(matrix, 3);
                Matrix4x4 gltfMatrix = new Matrix4x4(c0, c1, c2, c3);
                Matrix4x4 mirror = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
                Matrix4x4 unityMatrix = mirror * gltfMatrix * mirror;

                // Transform has no settable localMatrix property in 2022.1,
                // so decompose the matrix into position/rotation/scale.
                Vector3 nodePosition;
                Quaternion nodeRotation;
                Vector3 nodeScale;
                DecomposeMatrix(unityMatrix, out nodePosition, out nodeRotation, out nodeScale);
                nodeTransform.localPosition = nodePosition;
                nodeTransform.localRotation = nodeRotation;
                nodeTransform.localScale = nodeScale;
                return;
            }

            List<double> translation = GetDoubleArray(node, "translation");
            if (translation != null && translation.Count >= 3)
            {
                nodeTransform.localPosition = ConvertPosition((float)translation[0], (float)translation[1], (float)translation[2]);
            }

            List<double> rotation = GetDoubleArray(node, "rotation");
            if (rotation != null && rotation.Count >= 4)
            {
                // Mirrored quaternion for a Z reflection: (-x, -y, z, w).
                nodeTransform.localRotation = new Quaternion(
                    -(float)rotation[0], -(float)rotation[1], (float)rotation[2], (float)rotation[3]);
            }

            List<double> scale = GetDoubleArray(node, "scale");
            if (scale != null && scale.Count >= 3)
            {
                nodeTransform.localScale = new Vector3((float)scale[0], (float)scale[1], (float)scale[2]);
            }
        }

        private static Vector4 Column(List<double> m, int column)
        {
            int b = column * 4;
            return new Vector4((float)m[b], (float)m[b + 1], (float)m[b + 2], (float)m[b + 3]);
        }

        private static void DecomposeMatrix(Matrix4x4 matrix, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = new Vector3(matrix.m03, matrix.m13, matrix.m23);

            Vector3 column0 = new Vector3(matrix.m00, matrix.m10, matrix.m20);
            Vector3 column1 = new Vector3(matrix.m01, matrix.m11, matrix.m21);
            Vector3 column2 = new Vector3(matrix.m02, matrix.m12, matrix.m22);

            scale = new Vector3(column0.magnitude, column1.magnitude, column2.magnitude);
            if (Vector3.Dot(column0, Vector3.Cross(column1, column2)) < 0f)
            {
                scale.x = -scale.x;
            }

            Vector3 n0 = scale.x != 0f ? column0 / Mathf.Abs(scale.x) : column0;
            Vector3 n1 = scale.y != 0f ? column1 / Mathf.Abs(scale.y) : column1;
            Vector3 n2 = scale.z != 0f ? column2 / Mathf.Abs(scale.z) : column2;

            Matrix4x4 rotationOnly = new Matrix4x4(
                new Vector4(n0.x, n0.y, n0.z, 0f),
                new Vector4(n1.x, n1.y, n1.z, 0f),
                new Vector4(n2.x, n2.y, n2.z, 0f),
                new Vector4(0f, 0f, 0f, 1f));
            rotation = MatrixToQuaternion(rotationOnly);
        }

        private static Quaternion MatrixToQuaternion(Matrix4x4 m)
        {
            float trace = m.m00 + m.m11 + m.m22;
            if (trace > 0f)
            {
                float s = Mathf.Sqrt(trace + 1f) * 2f;
                return new Quaternion((m.m21 - m.m12) / s, (m.m02 - m.m20) / s, (m.m10 - m.m01) / s, 0.25f * s);
            }
            if (m.m00 > m.m11 && m.m00 > m.m22)
            {
                float s = Mathf.Sqrt(1f + m.m00 - m.m11 - m.m22) * 2f;
                return new Quaternion(0.25f * s, (m.m01 + m.m10) / s, (m.m02 + m.m20) / s, (m.m21 - m.m12) / s);
            }
            if (m.m11 > m.m22)
            {
                float s = Mathf.Sqrt(1f + m.m11 - m.m00 - m.m22) * 2f;
                return new Quaternion((m.m01 + m.m10) / s, 0.25f * s, (m.m12 + m.m21) / s, (m.m02 - m.m20) / s);
            }
            float s2 = Mathf.Sqrt(1f + m.m22 - m.m00 - m.m11) * 2f;
            return new Quaternion((m.m02 + m.m20) / s2, (m.m12 + m.m21) / s2, 0.25f * s2, (m.m10 - m.m01) / s2);
        }

        private static Vector3 ConvertPosition(float x, float y, float z)
        {
            return new Vector3(x, y, -z);
        }

        private void BuildMeshPrimitives(int meshIndex, string nodeName, Transform parent)
        {
            Dictionary<string, object> meshDict = GetDictAt(_meshes, meshIndex);
            if (meshDict == null)
            {
                return;
            }

            string meshName = GetString(meshDict, "name", nodeName);
            if (string.IsNullOrEmpty(meshName))
            {
                meshName = nodeName;
            }

            List<object> primitives = GetList(meshDict, "primitives");
            for (int p = 0; p < primitives.Count; p++)
            {
                Dictionary<string, object> primitive = primitives[p] as Dictionary<string, object>;
                if (primitive == null)
                {
                    continue;
                }

                int mode = GetInt(primitive, "mode", 4);
                if (mode != 4) // only triangles are supported
                {
                    continue;
                }

                Dictionary<string, object> attributes = GetDict(primitive, "attributes");
                if (attributes == null || !attributes.ContainsKey("POSITION"))
                {
                    continue;
                }

                List<Vector3> vertices = ReadVec3(GetInt(attributes, "POSITION", -1), true);
                if (vertices == null || vertices.Count == 0)
                {
                    continue;
                }

                string primitiveName = meshName + "_" + p.ToString(CultureInfo.InvariantCulture);
                Mesh mesh = new Mesh();
                mesh.name = primitiveName;
                mesh.vertices = vertices.ToArray();

                List<Vector3> normals = attributes.ContainsKey("NORMAL") ? ReadVec3(GetInt(attributes, "NORMAL", -1), true) : null;
                if (normals != null && normals.Count == vertices.Count)
                {
                    mesh.normals = normals.ToArray();
                }

                if (attributes.ContainsKey("TEXCOORD_0"))
                {
                    List<Vector2> uvs = ReadVec2(GetInt(attributes, "TEXCOORD_0", -1));
                    if (uvs != null && uvs.Count == vertices.Count)
                    {
                        mesh.uv = uvs.ToArray();
                    }
                }

                if (attributes.ContainsKey("COLOR_0"))
                {
                    List<Color> colors = ReadColors(GetInt(attributes, "COLOR_0", -1));
                    if (colors != null && colors.Count == vertices.Count)
                    {
                        mesh.colors = colors.ToArray();
                    }
                }

                List<int> indices = primitive.ContainsKey("indices")
                    ? ReadIndices(GetInt(primitive, "indices", -1))
                    : null;
                if (indices != null && indices.Count > 0)
                {
                    mesh.triangles = indices.ToArray();
                }
                else
                {
                    // Non-indexed: sequential triangles, flipped for Unity.
                    List<int> sequential = new List<int>();
                    for (int i = 0; i + 2 < vertices.Count; i += 3)
                    {
                        sequential.Add(i);
                        sequential.Add(i + 2);
                        sequential.Add(i + 1);
                    }
                    mesh.triangles = sequential.ToArray();
                }

                mesh.RecalculateBounds();
                if (normals == null || normals.Count != vertices.Count)
                {
                    mesh.RecalculateNormals();
                }
                if (mesh.uv != null && mesh.uv.Length == vertices.Count)
                {
                    try
                    {
                        mesh.RecalculateTangents();
                    }
                    catch (Exception exception)
                    {
                        if (!_warnedTangentFailure)
                        {
                            _warnedTangentFailure = true;
                            Debug.LogWarning("[Strange Theory GLB] Could not recalculate tangents (normal maps rely on them): " + exception.Message);
                        }
                    }
                }

                _createdMeshes.Add(mesh);

                GameObject meshObject = new GameObject(primitiveName);
                _createdGameObjects.Add(meshObject);
                meshObject.transform.SetParent(parent, false);

                MeshFilter meshFilter = meshObject.AddComponent<MeshFilter>();
                meshFilter.sharedMesh = mesh;

                MeshRenderer meshRenderer = meshObject.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = primitive.ContainsKey("material")
                    ? GetMaterial(GetInt(primitive, "material", -1))
                    : GetFallbackMaterial();
            }
        }

        // ------------------------------------------------------------------
        // Materials & textures (built-in Standard shader)
        // ------------------------------------------------------------------

        private Material GetFallbackMaterial()
        {
            if (_fallbackMaterial == null)
            {
                Shader shader = Shader.Find("Standard");
                _fallbackMaterial = shader != null ? new Material(shader) : new Material(Shader.Find("Diffuse"));
                _fallbackMaterial.name = "DefaultMaterial";
                _createdMaterials.Add(_fallbackMaterial);
            }
            return _fallbackMaterial;
        }

        private static void ConfigureStandardShaderMode(Material material, string alphaMode, double alphaCutoff)
        {
            if (material == null)
            {
                return;
            }

            bool isMask = string.Equals(alphaMode, "MASK", StringComparison.OrdinalIgnoreCase);
            bool isBlend = string.Equals(alphaMode, "BLEND", StringComparison.OrdinalIgnoreCase);

            // Unity's Standard shader stores the blend mode in _Mode:
            // 0=Opaque, 1=Cutout, 2=Fade, 3=Transparent. Setting renderQueue
            // without setting _Mode makes Unity complain that the queue is
            // outside the range for the selected blend mode and reset it.
            if (material.HasProperty("_Mode"))
            {
                material.SetFloat("_Mode", isMask ? 1f : isBlend ? 2f : 0f);
            }

            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");

            if (isMask)
            {
                material.EnableKeyword("_ALPHATEST_ON");
                if (material.HasProperty("_Cutoff"))
                {
                    material.SetFloat("_Cutoff", Mathf.Clamp01((float)alphaCutoff));
                }
                if (material.HasProperty("_SrcBlend"))
                {
                    material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                }
                if (material.HasProperty("_DstBlend"))
                {
                    material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                }
                if (material.HasProperty("_ZWrite"))
                {
                    material.SetFloat("_ZWrite", 1f);
                }
                material.renderQueue = 2450; // AlphaTest
            }
            else if (isBlend)
            {
                // glTF BLEND is ordinary alpha blending (not premultiplied),
                // which is the Standard shader's Fade mode.
                material.EnableKeyword("_ALPHABLEND_ON");
                if (material.HasProperty("_SrcBlend"))
                {
                    material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                }
                if (material.HasProperty("_DstBlend"))
                {
                    material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                }
                if (material.HasProperty("_ZWrite"))
                {
                    material.SetFloat("_ZWrite", 0f);
                }
                material.renderQueue = 3000; // Transparent
            }
            else
            {
                if (material.HasProperty("_SrcBlend"))
                {
                    material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                }
                if (material.HasProperty("_DstBlend"))
                {
                    material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                }
                if (material.HasProperty("_ZWrite"))
                {
                    material.SetFloat("_ZWrite", 1f);
                }
                material.renderQueue = 2000; // Geometry
            }
        }

        private Material GetMaterial(int materialIndex)
        {
            if (materialIndex < 0 || materialIndex >= _materials.Count)
            {
                return GetFallbackMaterial();
            }
            if (_materialCache[materialIndex] != null)
            {
                return _materialCache[materialIndex];
            }

            Dictionary<string, object> materialDict = GetDictAt(_materials, materialIndex);
            if (materialDict == null)
            {
                return GetFallbackMaterial();
            }

            Shader shader = Shader.Find("Standard");
            Material material = shader != null ? new Material(shader) : GetFallbackMaterial();
            string materialName = GetString(materialDict, "name", null);
            material.name = string.IsNullOrEmpty(materialName)
                ? "Material_" + materialIndex.ToString(CultureInfo.InvariantCulture)
                : materialName;

            Dictionary<string, object> pbr = GetDict(materialDict, "pbrMetallicRoughness");
            if (pbr != null)
            {
                List<double> baseColorFactor = GetDoubleArray(pbr, "baseColorFactor");
                if (baseColorFactor != null && baseColorFactor.Count >= 3)
                {
                    float alpha = baseColorFactor.Count > 3 ? (float)baseColorFactor[3] : 1f;
                    material.color = new Color((float)baseColorFactor[0], (float)baseColorFactor[1], (float)baseColorFactor[2], alpha);
                }

                Texture2D baseColorTexture = TextureFromSlot(GetDict(pbr, "baseColorTexture"));
                if (baseColorTexture != null)
                {
                    material.mainTexture = baseColorTexture;
                }

                if (pbr.ContainsKey("metallicFactor") && material.HasProperty("_Metallic"))
                {
                    material.SetFloat("_Metallic", (float)GetDouble(pbr, "metallicFactor", 1.0));
                }
                if (pbr.ContainsKey("roughnessFactor") && material.HasProperty("_Roughness"))
                {
                    material.SetFloat("_Roughness", (float)GetDouble(pbr, "roughnessFactor", 1.0));
                }

                // glTF stores roughness in G and metalness in B, but Unity
                // Standard's _MetallicGlossMap expects smoothness (1-roughness)
                // in G — so the texture is converted (green inverted) first.
                Texture2D metallicRoughnessTexture = GetMetallicGlossTexture(GetDict(pbr, "metallicRoughnessTexture"));
                if (metallicRoughnessTexture != null && material.HasProperty("_MetallicGlossMap"))
                {
                    material.SetTexture("_MetallicGlossMap", metallicRoughnessTexture);
                }
            }

            Dictionary<string, object> normalSlot = GetDict(materialDict, "normalTexture");
            if (normalSlot != null)
            {
                Texture2D normalTexture = TextureFromSlot(normalSlot);
                if (normalTexture != null && material.HasProperty("_BumpMap"))
                {
                    material.SetTexture("_BumpMap", normalTexture);
                    if (normalSlot.ContainsKey("scale") && material.HasProperty("_BumpScale"))
                    {
                        material.SetFloat("_BumpScale", (float)GetDouble(normalSlot, "scale", 1.0));
                    }
                }
            }

            Texture2D emissiveTexture = TextureFromSlot(GetDict(materialDict, "emissiveTexture"));
            if (emissiveTexture != null && material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", emissiveTexture);
                List<double> emissiveFactor = GetDoubleArray(materialDict, "emissiveFactor");
                if (emissiveFactor != null && emissiveFactor.Count >= 3 && material.HasProperty("_EmissionColor"))
                {
                    material.SetColor("_EmissionColor",
                        new Color((float)emissiveFactor[0], (float)emissiveFactor[1], (float)emissiveFactor[2], 1f));
                }
                material.EnableKeyword("_EMISSION");
            }

            string alphaMode = GetString(materialDict, "alphaMode", "OPAQUE");
            ConfigureStandardShaderMode(material, alphaMode, GetDouble(materialDict, "alphaCutoff", 0.5));

            if (GetBool(materialDict, "doubleSided", false) && material.HasProperty("_Cull"))
            {
                material.SetInt("_Cull", 0); // CullMode.Off
            }

            // glTF vertex colors multiply the base color. Unity's Standard
            // shader ignores vertex colors, so bake each material's average
            // vertex color into its color instead (this is what gives the
            // tree/foliage cards their green tint over the neutral atlas).
            Color vertexTint;
            if (_materialVertexTint.TryGetValue(materialIndex, out vertexTint))
            {
                Color currentColor = material.color;
                material.color = new Color(
                    currentColor.r * vertexTint.r,
                    currentColor.g * vertexTint.g,
                    currentColor.b * vertexTint.b,
                    currentColor.a * vertexTint.a);

                if (material.name.StartsWith("TC_Grass_Method", StringComparison.OrdinalIgnoreCase))
                {
                    Debug.Log("[Strange Theory GLB] Tree material '" + material.name + "' tinted from vertex colors: " + material.color);
                }
            }

            _materialCache[materialIndex] = material;
            _createdMaterials.Add(material);
            return material;
        }

        private Texture2D TextureFromSlot(Dictionary<string, object> slot)
        {
            if (slot == null)
            {
                return null;
            }
            int textureIndex = GetInt(slot, "index", -1);
            if (textureIndex < 0 || textureIndex >= _textures.Count)
            {
                return null;
            }
            Dictionary<string, object> textureDict = GetDictAt(_textures, textureIndex);
            if (textureDict == null)
            {
                return null;
            }
            int imageIndex = GetInt(textureDict, "source", -1);
            return imageIndex >= 0 ? GetImageTexture(imageIndex) : null;
        }

        // Explicitly copy the decoded pixels into a fresh texture and Apply().
        // Textures created during a ScriptedImporter run are only guaranteed
        // to serialize their pixel data if the pixels have been committed
        // this way; a bare LoadImage texture can end up empty/black in the
        // saved asset on some Unity versions.
        private Texture2D CommitTexturePixels(Texture2D source)
        {
            try
            {
                Color[] pixels = source.GetPixels();
                Texture2D committed = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true);
                committed.name = source.name;
                committed.SetPixels(pixels);
                committed.Apply(true, false);
                return committed;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory GLB] Could not commit pixels for texture '" + source.name + "' (" + exception.Message + "); keeping the LoadImage texture.");
                try
                {
                    source.Apply(true, false);
                }
                catch (Exception) { /* already warned above */ }
                return source;
            }
        }

        private Texture2D GetMetallicGlossTexture(Dictionary<string, object> slot)
        {
            Texture2D source = TextureFromSlot(slot);
            if (source == null)
            {
                return null;
            }

            int cacheKey = source.GetInstanceID();
            Texture2D cached;
            if (_metallicGlossCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            try
            {
                Color[] pixels = source.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i].r = 1f;
                    pixels[i].g = 1f - pixels[i].g; // roughness -> smoothness
                    pixels[i].a = 1f;
                }

                Texture2D converted = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true);
                converted.name = source.name + "_MetallicGloss";
                converted.SetPixels(pixels);
                converted.Apply(true, false);
                converted.wrapMode = TextureWrapMode.Repeat;
                converted.filterMode = FilterMode.Bilinear;

                _createdTextures.Add(converted);
                _metallicGlossCache[cacheKey] = converted;
                return converted;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory GLB] Could not convert metallic/roughness texture '" + source.name + "': " + exception.Message);
                return source;
            }
        }

        private string GetExtractedTexturePath(int imageIndex, Dictionary<string, object> imageDict)
        {
            if (string.IsNullOrEmpty(_assetPath))
            {
                return null;
            }

            string mimeType = GetString(imageDict, "mimeType", "");
            string extension = mimeType.IndexOf("png", StringComparison.OrdinalIgnoreCase) >= 0 ? ".png" : ".jpg";
            string glbDir = Path.GetDirectoryName(_assetPath).Replace('\\', '/');
            string extractedDir = Path.GetDirectoryName(glbDir).Replace('\\', '/') + "/ExtractedTextures";
            return extractedDir + "/image_" + imageIndex.ToString("D3", CultureInfo.InvariantCulture) + extension;
        }

        private Texture2D GetImageTexture(int imageIndex)
        {
            if (imageIndex < 0 || imageIndex >= _images.Count)
            {
                return null;
            }
            if (_imageTextureCache[imageIndex] != null)
            {
                return _imageTextureCache[imageIndex];
            }

            // Preferred path: a real texture file extracted next to the GLB
            // (HouseFurniture/ExtractedTextures/image_###.png|.jpg), imported
            // by Unity's normal texture importer (correct sRGB handling).
            // Falls back to decoding the embedded image bytes below.
            Dictionary<string, object> imageDictForExternal = GetDictAt(_images, imageIndex);
            if (imageDictForExternal != null)
            {
                string externalPath = GetExtractedTexturePath(imageIndex, imageDictForExternal);
                Texture2D externalTexture = !string.IsNullOrEmpty(externalPath)
                    ? AssetDatabase.LoadAssetAtPath<Texture2D>(externalPath)
                    : null;
                if (externalTexture != null)
                {
                    _imageTextureCache[imageIndex] = externalTexture;
                    _texturesLoaded++;
                    return externalTexture;
                }
            }

            Dictionary<string, object> imageDict = GetDictAt(_images, imageIndex);
            if (imageDict == null)
            {
                return null;
            }

            int bufferViewIndex = GetInt(imageDict, "bufferView", -1);
            if (bufferViewIndex < 0)
            {
                if (!_warnedExternalImages)
                {
                    _warnedExternalImages = true;
                    Debug.LogWarning("[Strange Theory GLB] External (uri) textures are not supported by the built-in importer; " +
                                     "affected materials will import without that texture.");
                }
                return null;
            }

            Dictionary<string, object> bufferView = GetDictAt(_bufferViews, bufferViewIndex);
            if (bufferView == null)
            {
                return null;
            }

            int offset = GetInt(bufferView, "byteOffset", 0);
            int length = GetInt(bufferView, "byteLength", 0);
            if (offset < 0 || length <= 0 || offset + length > _bin.Length)
            {
                Debug.LogWarning("[Strange Theory GLB] Image " + imageIndex + " points outside the binary chunk; skipping it.");
                return null;
            }

            byte[] imageBytes = new byte[length];
            Array.Copy(_bin, offset, imageBytes, 0, length);

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            string imageName = GetString(imageDict, "name", null);
            texture.name = string.IsNullOrEmpty(imageName)
                ? "Texture_" + imageIndex.ToString(CultureInfo.InvariantCulture)
                : imageName;

            bool loaded = texture.LoadImage(imageBytes);
            if (!loaded)
            {
                _texturesFailed++;
                Debug.LogWarning("[Strange Theory GLB] Could not decode image '" + texture.name + "'.");
                return null;
            }

            _texturesLoaded++;
            texture = CommitTexturePixels(texture);

            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;

            _imageTextureCache[imageIndex] = texture;
            _createdTextures.Add(texture);
            return texture;
        }

        // ------------------------------------------------------------------
        // Accessor reading
        // ------------------------------------------------------------------

        private List<double[]> ReadAllComponents(int accessorIndex)
        {
            List<double[]> result = new List<double[]>();
            Dictionary<string, object> accessor = GetDictAt(_accessors, accessorIndex);
            if (accessor == null || !accessor.ContainsKey("bufferView"))
            {
                return result;
            }

            Dictionary<string, object> bufferView = GetDictAt(_bufferViews, GetInt(accessor, "bufferView", -1));
            if (bufferView == null)
            {
                return result;
            }

            int componentType = GetInt(accessor, "componentType", 5126);
            int componentCount = ComponentCount(GetString(accessor, "type", "SCALAR"));
            int componentSize = ComponentSize(componentType);
            int count = GetInt(accessor, "count", 0);
            bool normalized = GetBool(accessor, "normalized", false);

            int stride = GetInt(bufferView, "byteStride", 0);
            if (stride <= 0)
            {
                stride = componentCount * componentSize;
            }
            int start = GetInt(bufferView, "byteOffset", 0) + GetInt(accessor, "byteOffset", 0);

            for (int i = 0; i < count; i++)
            {
                double[] values = new double[componentCount];
                for (int c = 0; c < componentCount; c++)
                {
                    int elementOffset = start + i * stride + c * componentSize;
                    if (elementOffset < 0 || elementOffset + componentSize > _bin.Length)
                    {
                        throw new InvalidDataException("Accessor data runs past the end of the GLB binary chunk.");
                    }
                    values[c] = ReadComponent(_bin, elementOffset, componentType, normalized);
                }
                result.Add(values);
            }

            return result;
        }

        private List<Vector3> ReadVec3(int accessorIndex, bool mirrorZ)
        {
            List<Vector3> vectors = new List<Vector3>();
            foreach (double[] v in ReadAllComponents(accessorIndex))
            {
                if (v.Length < 3)
                {
                    continue;
                }
                vectors.Add(new Vector3((float)v[0], (float)v[1], mirrorZ ? -(float)v[2] : (float)v[2]));
            }
            return vectors;
        }

        private List<Vector2> ReadVec2(int accessorIndex)
        {
            List<Vector2> vectors = new List<Vector2>();
            foreach (double[] v in ReadAllComponents(accessorIndex))
            {
                if (v.Length < 2)
                {
                    continue;
                }
                vectors.Add(new Vector2((float)v[0], (float)v[1]));
            }
            return vectors;
        }

        private List<Color> ReadColors(int accessorIndex)
        {
            List<Color> colors = new List<Color>();
            foreach (double[] v in ReadAllComponents(accessorIndex))
            {
                if (v.Length < 3)
                {
                    continue;
                }
                float alpha = v.Length > 3 ? (float)v[3] : 1f;
                colors.Add(new Color((float)v[0], (float)v[1], (float)v[2], alpha));
            }
            return colors;
        }

        private List<int> ReadIndices(int accessorIndex)
        {
            List<int> indices = new List<int>();
            foreach (double[] v in ReadAllComponents(accessorIndex))
            {
                if (v.Length >= 1)
                {
                    indices.Add((int)v[0]);
                }
            }

            // Flip winding: mirroring Z flips triangle orientation, and
            // Unity (left-handed) needs the opposite winding to face out.
            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                int tmp = indices[i + 1];
                indices[i + 1] = indices[i + 2];
                indices[i + 2] = tmp;
            }

            return indices;
        }

        private static int ComponentCount(string gltfType)
        {
            switch (gltfType)
            {
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                case "MAT2": return 4;
                case "MAT3": return 9;
                case "MAT4": return 16;
                default: return 1; // SCALAR
            }
        }

        private static int ComponentSize(int componentType)
        {
            switch (componentType)
            {
                case 5120: // BYTE
                case 5121: // UNSIGNED_BYTE
                    return 1;
                case 5122: // SHORT
                case 5123: // UNSIGNED_SHORT
                    return 2;
                default: // 5125 UNSIGNED_INT, 5126 FLOAT
                    return 4;
            }
        }

        private static double ReadComponent(byte[] data, int offset, int componentType, bool normalized)
        {
            switch (componentType)
            {
                case 5126: // FLOAT
                    return BitConverter.ToSingle(data, offset);
                case 5125: // UNSIGNED_INT
                    {
                        double v = BitConverter.ToUInt32(data, offset);
                        return normalized ? v / 4294967295.0 : v;
                    }
                case 5123: // UNSIGNED_SHORT
                    {
                        double v = BitConverter.ToUInt16(data, offset);
                        return normalized ? v / 65535.0 : v;
                    }
                case 5122: // SHORT
                    {
                        double v = BitConverter.ToInt16(data, offset);
                        return normalized ? Math.Max(-1.0, Math.Min(1.0, v / 32767.0)) : v;
                    }
                case 5121: // UNSIGNED_BYTE
                    {
                        double v = data[offset];
                        return normalized ? v / 255.0 : v;
                    }
                case 5120: // BYTE
                    {
                        double v = (sbyte)data[offset];
                        return normalized ? Math.Max(-1.0, Math.Min(1.0, v / 127.0)) : v;
                    }
                default:
                    return 0.0;
            }
        }

        // ------------------------------------------------------------------
        // JSON model helpers
        // ------------------------------------------------------------------

        private static Dictionary<string, object> GetDictAt(List<object> list, int index)
        {
            if (list == null || index < 0 || index >= list.Count)
            {
                return null;
            }
            return list[index] as Dictionary<string, object>;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null)
            {
                return null;
            }
            object value;
            return dict.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        private static List<object> GetList(Dictionary<string, object> dict, string key)
        {
            List<object> empty = new List<object>();
            if (dict == null)
            {
                return empty;
            }
            object value;
            List<object> list = dict.TryGetValue(key, out value) ? value as List<object> : null;
            return list != null ? list : empty;
        }

        private static double GetNumber(object value, double fallback)
        {
            return value is double ? (double)value : fallback;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict == null)
            {
                return fallback;
            }
            object value;
            return dict.TryGetValue(key, out value) ? (int)GetNumber(value, fallback) : fallback;
        }

        private static double GetDouble(Dictionary<string, object> dict, string key, double fallback)
        {
            if (dict == null)
            {
                return fallback;
            }
            object value;
            return dict.TryGetValue(key, out value) ? GetNumber(value, fallback) : fallback;
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            if (dict == null)
            {
                return fallback;
            }
            object value;
            string s = dict.TryGetValue(key, out value) ? value as string : null;
            return s != null ? s : fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (dict == null)
            {
                return fallback;
            }
            object value;
            return dict.TryGetValue(key, out value) && value is bool ? (bool)value : fallback;
        }

        private static List<double> GetDoubleArray(Dictionary<string, object> dict, string key)
        {
            if (dict == null)
            {
                return null;
            }
            object value;
            List<object> list = dict.TryGetValue(key, out value) ? value as List<object> : null;
            if (list == null)
            {
                return null;
            }
            List<double> numbers = new List<double>(list.Count);
            foreach (object item in list)
            {
                numbers.Add(GetNumber(item, 0.0));
            }
            return numbers;
        }
    }

    /// <summary>
    /// Minimal JSON parser producing Dictionary&lt;string,object&gt; /
    /// List&lt;object&gt; / string / double / bool / null. Unity's JsonUtility
    /// cannot represent glTF's attribute maps, and Newtonsoft JSON would
    /// need an external package download — so the importer carries this
    /// small self-contained parser instead. Numbers are doubles, which is
    /// exact enough for glTF indices (accessor indices are small integers).
    /// </summary>
    internal static class MiniJson
    {
        public static object Parse(string text)
        {
            Parser parser = new Parser(text);
            parser.SkipWhitespace();
            object value = parser.ParseValue();
            parser.SkipWhitespace();
            return value;
        }

        private class Parser
        {
            private readonly string _text;
            private int _index;
            private readonly int _length;

            public Parser(string text)
            {
                _text = text;
                _length = text.Length;
                _index = 0;
            }

            public void SkipWhitespace()
            {
                while (_index < _length && char.IsWhiteSpace(_text[_index]))
                {
                    _index++;
                }
            }

            public object ParseValue()
            {
                if (_index >= _length)
                {
                    return null;
                }

                char c = _text[_index];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') return ParseLiteral("true", true);
                if (c == 'f') return ParseLiteral("false", false);
                if (c == 'n') return ParseLiteral("null", null);
                return ParseNumber();
            }

            private object ParseLiteral(string literal, object value)
            {
                if (_index + literal.Length <= _length &&
                    string.Compare(_text, _index, literal, 0, literal.Length, StringComparison.Ordinal) == 0)
                {
                    _index += literal.Length;
                    return value;
                }
                throw new FormatException("Invalid JSON literal at index " + _index + ".");
            }

            private Dictionary<string, object> ParseObject()
            {
                Dictionary<string, object> dict = new Dictionary<string, object>();
                _index++; // '{'
                SkipWhitespace();
                if (_index < _length && _text[_index] == '}')
                {
                    _index++;
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    string key = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    SkipWhitespace();
                    dict[key] = ParseValue();
                    SkipWhitespace();
                    if (_index < _length && _text[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    Expect('}');
                    return dict;
                }
            }

            private List<object> ParseArray()
            {
                List<object> list = new List<object>();
                _index++; // '['
                SkipWhitespace();
                if (_index < _length && _text[_index] == ']')
                {
                    _index++;
                    return list;
                }

                while (true)
                {
                    SkipWhitespace();
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_index < _length && _text[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    Expect(']');
                    return list;
                }
            }

            private string ParseString()
            {
                Expect('"');
                StringBuilder builder = new StringBuilder();
                while (_index < _length)
                {
                    char c = _text[_index++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }
                    if (c == '\\' && _index < _length)
                    {
                        char escaped = _text[_index++];
                        switch (escaped)
                        {
                            case '"': builder.Append('"'); break;
                            case '\\': builder.Append('\\'); break;
                            case '/': builder.Append('/'); break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_index + 4 <= _length)
                                {
                                    string hex = _text.Substring(_index, 4);
                                    _index += 4;
                                    int code = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                    builder.Append((char)code);
                                }
                                break;
                            default: builder.Append(escaped); break;
                        }
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }
                throw new FormatException("Unterminated JSON string.");
            }

            private object ParseNumber()
            {
                int start = _index;
                while (_index < _length && "+-0123456789.eE".IndexOf(_text[_index]) >= 0)
                {
                    _index++;
                }
                string numberText = _text.Substring(start, _index - start);
                return double.Parse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private void Expect(char expected)
            {
                if (_index >= _length || _text[_index] != expected)
                {
                    throw new FormatException("Expected '" + expected + "' at JSON index " + _index + ".");
                }
                _index++;
            }
        }
    }
}
