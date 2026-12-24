using MapEditorLibrary;
using MapEditorLibrary.CCEngine;
using MapEditorLibrary.GameMath;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Rampastring.XNAUI;
using System;
using System.Buffers;
using System.Collections.Generic;
using static MapEditorLibrary.CCEngine.VxlFile;
using Color = Microsoft.Xna.Framework.Color;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace TSMapEditor.Rendering.ObjectRenderers;

public class VxlRenderer
{
    private const float ModelScale = 0.025f;
    private static readonly Matrix Scale = Matrix.CreateScale(ModelScale, ModelScale, ModelScale);
    private static readonly Vector3 CameraPosition = new(0.0f, 0.0f, 20.0f);
    private static readonly Vector3 CameraTarget = Vector3.Zero;
    private static readonly Matrix View = Matrix.CreateLookAt(CameraPosition, CameraTarget, Vector3.Up);

    private const float NearClip = 0.01f; // the near clipping plane distance
    private const float FarClip = 100f; // the far clipping plane distance

    private static readonly Vector3 TSLight = -Vector3.UnitX;
    private static readonly Vector3 YRLight = Vector3.Transform(-Vector3.UnitX,
        Matrix.CreateRotationZ(MathHelper.ToRadians(45f)));

    private static readonly float SlopeAngle = MathHelper.ToRadians(27.5f);

    // Static table for creating triangles out of vertices
    private static readonly int[][] VertexIndexTriangles =
    {
        new [] { 0, 1, 2 }, new [] { 2, 3, 0 }, // up
        new [] { 7, 6, 5 }, new [] { 5, 4, 7 }, // down
        new [] { 4, 5, 1 }, new [] { 1, 0, 4 }, // forward
        new [] { 3, 2, 6 }, new [] { 6, 7, 3 }, // backward
        new [] { 1, 5, 6 }, new [] { 6, 2, 1 }, // right
        new [] { 4, 0, 3 }, new [] { 3, 7, 4 }, // left
    };

    // Voxels are drawn as cubes with a size of 1, so a larger scale leaves gaps between them
    private const float MaxGaplessScale = 1.001f;

    private const int VerticesPerVoxel = 8;
    private const int IndicesPerVoxel = 12 * 3;

    // Corners of a voxel's cube relative to its center
    private static readonly Vector3[] CornerOffsets =
    {
        new(-0.5f, 0.5f, -0.5f), // A1 // 0
        new(0.5f, 0.5f, -0.5f), // B1 // 1
        new(0.5f, 0.5f, 0.5f), // C1 // 2
        new(-0.5f, 0.5f, 0.5f), // D1 // 3

        new(-0.5f, -0.5f, -0.5f), // A2 // 4
        new(0.5f, -0.5f, -0.5f), // B2 // 5
        new(0.5f, -0.5f, 0.5f), // C2 // 6
        new(-0.5f, -0.5f, 0.5f) // D2 // 7
    };

    // Normals of the cube's faces, in the order of VertexIndexTriangles and the bits of a face mask
    private static readonly Vector3[] FaceNormals =
    {
        Vector3.UnitY, -Vector3.UnitY, -Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX
    };

    /// <summary>
    /// The cube corners used by each face mask, and the triangle indices into those corners.
    /// </summary>
    private static readonly (int[] Corners, int[] Indices)[] FaceMaskGeometry = BuildFaceMaskGeometry();

    private static (int[] Corners, int[] Indices)[] BuildFaceMaskGeometry()
    {
        var geometry = new (int[] Corners, int[] Indices)[1 << FaceNormals.Length];

        for (int faceMask = 0; faceMask < geometry.Length; faceMask++)
        {
            var corners = new List<int>();
            var indices = new List<int>();

            for (int i = 0; i < VertexIndexTriangles.Length; i++)
            {
                // Each face consists of two triangles
                if ((faceMask & (1 << (i / 2))) == 0)
                    continue;

                foreach (int corner in VertexIndexTriangles[i])
                {
                    int localIndex = corners.IndexOf(corner);
                    if (localIndex < 0)
                    {
                        localIndex = corners.Count;
                        corners.Add(corner);
                    }

                    indices.Add(localIndex);
                }
            }

            geometry[faceMask] = (corners.ToArray(), indices.ToArray());
        }

        return geometry;
    }

    /// <summary>
    /// Renders a voxel model. Returns the regular image and, if requested, the remap image.
    /// </summary>
    public static (Color[] Pixels, Color[] RemapPixels, int Width, int Height, Point2D Offset) Render(GraphicsDevice graphicsDevice, byte facing, RampType ramp,
        VxlFile vxl, HvaFile hva, Palette palette, VplFile vpl = null, bool withRemap = false)
    {
        if (vxl.Sections.Count > hva.Sections.Count)
            return (null, null, 0, 0, Point2D.Zero);

        /*********** Voxel space setup **********/

        float rotationFromFacing = 2 * (float)Math.PI * ((float)facing / Constants.FacingMax);

        Matrix tilt = Matrix.Identity;

        // Rotate the X axis to be parallel to the tilt of the slope, then rotate around this axis
        if (ramp is > RampType.None and < RampType.DoubleUpSWNE)
        {
            Matrix rotateTiltAxis = Matrix.CreateRotationZ(-MathHelper.ToRadians(SlopeAxisZAngles[(int)ramp - 1]));
            rotateTiltAxis *= Matrix.CreateRotationX(MathHelper.ToRadians(-60f));

            Vector3 tiltAxis = Vector3.Transform(Vector3.UnitX, rotateTiltAxis);
            tilt = Matrix.CreateFromAxisAngle(tiltAxis, SlopeAngle);
        }

        // Rotates to the game's north
        Matrix rotateToWorld = Matrix.CreateRotationZ(MathHelper.ToRadians(45f) - rotationFromFacing);
        rotateToWorld *= Matrix.CreateRotationX(MathHelper.ToRadians(-60f));
        Matrix world = rotateToWorld * tilt * Scale;

        // The camera is orthographic, so the same faces point away from it for every voxel
        int frontFaceMask = 0;

        for (int i = 0; i < FaceNormals.Length; i++)
        {
            if (Vector3.TransformNormal(FaceNormals[i], world).Z > -0.0001f)
                frontFaceMask |= 1 << i;
        }

        int maxVoxelCount = 0;

        foreach (var section in vxl.Sections)
        {
            for (int x = 0; x < section.SizeX; x++)
            {
                for (int y = 0; y < section.SizeY; y++)
                    maxVoxelCount += section.Spans[x, y].Voxels.Count;
            }
        }

        var vertexData = ArrayPool<VertexPositionColor>.Shared.Rent(maxVoxelCount * VerticesPerVoxel);
        var vertexIndices = ArrayPool<int>.Shared.Rent(maxVoxelCount * IndicesPerVoxel);
        int vertexCount = 0;
        int indexCount = 0;

        Rectangle imageBounds = new Rectangle();

        foreach (var section in vxl.Sections)
        {
            byte[] normalIndexToVplPage =
                PreCalculateLighting(section.GetNormals(), rotationFromFacing);

            var sectionHvaTransform = hva.LoadMatrix(section.Index);
            sectionHvaTransform.M41 *= section.HvaMatrixScale;
            sectionHvaTransform.M42 *= section.HvaMatrixScale;
            sectionHvaTransform.M43 *= section.HvaMatrixScale;

            var sectionTranslation = Matrix.CreateTranslation(section.MinBounds);
            var sectionScale = Matrix.CreateScale(section.Scale);

            // Move to the origin, transform however the .hva tells us, then scale
            var sectionTransform = sectionScale * sectionHvaTransform * sectionTranslation;

            int sizeX = section.SizeX;
            int sizeY = section.SizeY;
            int sizeZ = section.SizeZ;

            // If there are no gaps between the voxels, faces that touch a neighbouring voxel can't be seen
            float maxScale = Math.Max(section.ScaleX, Math.Max(section.ScaleY, section.ScaleZ));
            bool cullTouchingFaces = maxScale < MaxGaplessScale && HasOnlyTranslation(sectionHvaTransform);
            bool[] occupied = null;

            if (cullTouchingFaces)
            {
                int gridLength = sizeX * sizeY * sizeZ;
                occupied = ArrayPool<bool>.Shared.Rent(gridLength);
                Array.Clear(occupied, 0, gridLength);

                for (int x = 0; x < sizeX; x++)
                {
                    for (int y = 0; y < sizeY; y++)
                    {
                        foreach (Voxel voxel in section.Spans[x, y].Voxels)
                        {
                            if (GetColorIndex(voxel, vpl, normalIndexToVplPage) != 0)
                                occupied[(x * sizeY + y) * sizeZ + voxel.Z] = true;
                        }
                    }
                }
            }

            bool IsOccupied(int x, int y, int z) =>
                x >= 0 && y >= 0 && z >= 0 && x < sizeX && y < sizeY && z < sizeZ && occupied[(x * sizeY + y) * sizeZ + z];

            for (int x = 0; x < sizeX; x++)
            {
                for (int y = 0; y < sizeY; y++)
                {
                    foreach (Voxel voxel in section.Spans[x, y].Voxels)
                    {
                        byte colorIndex = GetColorIndex(voxel, vpl, normalIndexToVplPage);

                        // Don't draw first color in the palette.
                        if (colorIndex == 0)
                            continue;

                        int faceMask = frontFaceMask;

                        if (cullTouchingFaces)
                        {
                            for (int i = 0; i < FaceNormals.Length; i++)
                            {
                                Vector3 normal = FaceNormals[i];

                                if (IsOccupied(x + (int)normal.X, y + (int)normal.Y, voxel.Z + (int)normal.Z))
                                    faceMask &= ~(1 << i);
                            }
                        }

                        if (faceMask == 0)
                            continue;

                        Vector3 position = new Vector3(voxel.X, voxel.Y, voxel.Z);
                        Vector3 transformedPosition = Vector3.Transform(position, sectionTransform);

                        // Draw the palette index, the actual colors are looked up after rendering
                        var color = new Color(colorIndex, (byte)0, (byte)0, (byte)255);

                        RenderVoxel(transformedPosition, color, faceMask, vertexData, ref vertexCount, vertexIndices, ref indexCount);
                    }
                }
            }

            if (occupied != null)
                ArrayPool<bool>.Shared.Return(occupied);

            Rectangle sectionImageBounds = GetSectionBounds(section, world, sectionTransform);
            imageBounds = Rectangle.Union(imageBounds, sectionImageBounds);
        }

        /********** Rendering *********/

        // Hack to fix bounds, scale them up by 2
        imageBounds = new Rectangle(imageBounds.X - imageBounds.Width / 2, imageBounds.Y - imageBounds.Height / 2,
            imageBounds.Width * 2, imageBounds.Height * 2);

        // The model is actually empty, return null so we can draw replacement text
        if (vertexCount == 0)
        {
            ArrayPool<VertexPositionColor>.Shared.Return(vertexData);
            ArrayPool<int>.Shared.Return(vertexIndices);

            return (null, null, 0, 0, Point2D.Zero);
        }

        var renderTarget = new RenderTarget2D(graphicsDevice, Convert.ToInt32(imageBounds.Width / ModelScale), Convert.ToInt32(imageBounds.Height / ModelScale), false, SurfaceFormat.Color, DepthFormat.Depth24);
        Renderer.PushRenderTarget(renderTarget);

        graphicsDevice.Clear(Color.Transparent);
        graphicsDevice.DepthStencilState = DepthStencilState.Default;

        Matrix projection = Matrix.CreateOrthographic(imageBounds.Width, imageBounds.Height, NearClip, FarClip);

        BasicEffect basicEffect = new BasicEffect(graphicsDevice);
        basicEffect.VertexColorEnabled = true;
        basicEffect.View = View;
        basicEffect.Projection = projection;
        basicEffect.World = world;

        VertexBuffer vertexBuffer = new VertexBuffer(
            graphicsDevice,
            typeof(VertexPositionColor),
            vertexCount,
            BufferUsage.None);
        vertexBuffer.SetData(vertexData, 0, vertexCount);

        IndexBuffer triangleListIndexBuffer = new IndexBuffer(
            graphicsDevice,
            IndexElementSize.ThirtyTwoBits,
            indexCount,
            BufferUsage.None);
        triangleListIndexBuffer.SetData(vertexIndices, 0, indexCount);

        ArrayPool<VertexPositionColor>.Shared.Return(vertexData);
        ArrayPool<int>.Shared.Return(vertexIndices);

        graphicsDevice.Indices = triangleListIndexBuffer;
        graphicsDevice.SetVertexBuffer(vertexBuffer);

        foreach (EffectPass pass in basicEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, indexCount / 3);
        }

        var (pixels, width, height, offset) = Helpers.ReadCroppedTexturePixels(renderTarget);

        Renderer.PopRenderTarget();
        renderTarget.Dispose();
        basicEffect.Dispose();
        vertexBuffer.Dispose();
        triangleListIndexBuffer.Dispose();

        Color[] remapPixels = withRemap ? new Color[pixels.Length] : null;

        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A == 0)
                continue;

            byte colorIndex = pixels[i].R;
            Color color = palette.Data[colorIndex].ToXnaColor();
            pixels[i] = color;

            if (remapPixels != null && colorIndex is >= 0x10 and <= 0x1F)
            {
                // The remap colors form a brightened grayscale remap mask.
                float remapColor = Math.Max(color.R / 255.0f, Math.Max(color.G / 255.0f, color.B / 255.0f));
                remapColor *= Constants.RemapBrightenFactor;
                remapPixels[i] = new Color(remapColor, remapColor, remapColor, color.A);
            }
        }

        return (pixels, remapPixels, width, height, offset);
    }

    private static byte GetColorIndex(Voxel voxel, VplFile vpl, byte[] normalIndexToVplPage)
    {
        return vpl?.GetPaletteIndex(normalIndexToVplPage[voxel.NormalIndex], voxel.ColorIndex) ?? voxel.ColorIndex;
    }

    private static bool HasOnlyTranslation(Matrix matrix)
    {
        matrix.Translation = Vector3.Zero;
        return matrix == Matrix.Identity;
    }

    private static readonly int[] SlopeAxisZAngles =
    {
        135, -135, -45, 45,
        180, -90, 0, 90,
        180, -90, 0, 90,
        180, -90, 0, 90,
        180, -90, 0, 90
    };

    private static void RenderVoxel(Vector3 position, Color color, int faceMask, VertexPositionColor[] vertices, ref int vertexCount, int[] vertexIndices, ref int indexCount)
    {
        var (corners, indices) = FaceMaskGeometry[faceMask];
        int firstVertex = vertexCount;

        for (int i = 0; i < corners.Length; i++)
            vertices[vertexCount++] = new VertexPositionColor(position + CornerOffsets[corners[i]], color);

        for (int i = 0; i < indices.Length; i++)
            vertexIndices[indexCount++] = indices[i] + firstVertex;
    }

    // This uses the Blinn-Phong reflection model
    // Used sometimes in YR, present but not used in TS
    private static byte[] PreCalculateLighting(Vector3[] normalsTable, float rotation)
    {
        Vector3 light = Constants.IsRA2YR ?
            Vector3.Transform(YRLight, Matrix.CreateRotationZ(rotation - MathHelper.ToRadians(45))) : 
            Vector3.Transform(TSLight, Matrix.CreateRotationZ(rotation - MathHelper.ToRadians(45)));

        Vector3 viewer = Vector3.UnitZ;

        // Halfway vector between light direction and view direction (Blinn-Phong model)
        Vector3 halfway = light + viewer;
        halfway.Normalize();

        // Constant used in YR
        const float specularStrength = 3.0f;

        byte[] normalIndexToVplPage = new byte[256];

        for (int i = 0; i < normalsTable.Length; i++)
        {
            // Lambertian diffuse term: cosine of angle between normal and light
            float diffuse = Vector3.Dot(normalsTable[i], light);

            // Specular term: cosine of angle between normal and halfway vector
            float halfwayDot = Vector3.Dot(normalsTable[i], halfway);

            // Specular boost (empirical) - the formula adjusts how specular highlights behave
            float specular = halfwayDot / (specularStrength - halfwayDot * specularStrength + halfwayDot);

            // Clamp both values to [0, inf)
            specular = specular >= 0.0f ? specular : 0.0f;
            diffuse = diffuse >= 0.0f ? diffuse : 0.0f;

            // Final brightness contribution
            float brightness = diffuse + specular;

            byte page = (byte)Math.Clamp(brightness * 16.0, 0, 255);

            normalIndexToVplPage[i] = page;
        }

        normalIndexToVplPage[253] = 16;
        normalIndexToVplPage[254] = 16;
        normalIndexToVplPage[255] = 16;

        return normalIndexToVplPage;
    }

    private static Rectangle GetSectionBounds(Section section, Matrix worldTransform, Matrix sectionTransform)
    {
        worldTransform = sectionTransform * worldTransform;

        // floor rect of the bounding box
        Vector3 floorTopLeft = new Vector3(0, 0, 0);
        Vector3 floorTopRight = new Vector3(section.SpanX, 0, 0);
        Vector3 floorBottomRight = new Vector3(section.SpanX, section.SpanY, 0);
        Vector3 floorBottomLeft = new Vector3(0, section.SpanY, 0);

        // ceil rect of the bounding box
        Vector3 ceilTopLeft = new Vector3(0, 0, section.SpanZ);
        Vector3 ceilTopRight = new Vector3(section.SpanX, 0, section.SpanZ);
        Vector3 ceilBottomRight = new Vector3(section.SpanX, section.SpanY, section.SpanZ);
        Vector3 ceilBottomLeft = new Vector3(0, section.SpanY, section.SpanZ);

        // apply transformations
        floorTopLeft = Vector3.Transform(floorTopLeft, worldTransform);
        floorTopRight = Vector3.Transform(floorTopRight, worldTransform);
        floorBottomRight = Vector3.Transform(floorBottomRight, worldTransform);
        floorBottomLeft = Vector3.Transform(floorBottomLeft, worldTransform);

        ceilTopLeft = Vector3.Transform(ceilTopLeft, worldTransform);
        ceilTopRight = Vector3.Transform(ceilTopRight, worldTransform);
        ceilBottomRight = Vector3.Transform(ceilBottomRight, worldTransform);
        ceilBottomLeft = Vector3.Transform(ceilBottomLeft, worldTransform);

        int FminX = (int)Math.Floor(Math.Min(Math.Min(Math.Min(floorTopLeft.X, floorTopRight.X), floorBottomRight.X), floorBottomLeft.X));
        int FmaxX = (int)Math.Ceiling(Math.Max(Math.Max(Math.Max(floorTopLeft.X, floorTopRight.X), floorBottomRight.X), floorBottomLeft.X));
        int FminY = (int)Math.Floor(Math.Min(Math.Min(Math.Min(floorTopLeft.Y, floorTopRight.Y), floorBottomRight.Y), floorBottomLeft.Y));
        int FmaxY = (int)Math.Ceiling(Math.Max(Math.Max(Math.Max(floorTopLeft.Y, floorTopRight.Y), floorBottomRight.Y), floorBottomLeft.Y));

        int TminX = (int)Math.Floor(Math.Min(Math.Min(Math.Min(ceilTopLeft.X, ceilTopRight.X), ceilBottomRight.X), ceilBottomLeft.X));
        int TmaxX = (int)Math.Ceiling(Math.Max(Math.Max(Math.Max(ceilTopLeft.X, ceilTopRight.X), ceilBottomRight.X), ceilBottomLeft.X));
        int TminY = (int)Math.Floor(Math.Min(Math.Min(Math.Min(ceilTopLeft.Y, ceilTopRight.Y), ceilBottomRight.Y), ceilBottomLeft.Y));
        int TmaxY = (int)Math.Ceiling(Math.Max(Math.Max(Math.Max(ceilTopLeft.Y, ceilTopRight.Y), ceilBottomRight.Y), ceilBottomLeft.Y));

        int minX = Math.Min(FminX, TminX);
        int maxX = Math.Max(FmaxX, TmaxX);
        int minY = Math.Min(FminY, TminY);
        int maxY = Math.Max(FmaxY, TmaxY);

        return new Rectangle(minX, minY, maxX - minX, maxY - minY);
    }
}
