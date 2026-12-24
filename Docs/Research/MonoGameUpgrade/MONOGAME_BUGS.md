# MonoGame 3.8.6.1 Vulkan problems (draft report, not sent)

Windows 11, NVIDIA RTX 3060 (driver 621.47), Vulkan SDK 1.4.370.0. Found while porting a deferred renderer.
Line references are to the `v3.8.6` tag; `develop` had the same sampler code on 2026-12-24.

## Effects

1. A texture or sampler without `register` is compiled to slot -32; the first draw throws.
2. A texture and sampler in different slots do not bind. `ShaderProfile.Vulkan.cs` emits a `SAMPLER` binding in the
   same range as textures (both shifts are 32), and `MGVK_UpdateDescriptors` handles only combined and sampled images.
   Black output or an access violation.
3. A `Load`-only texture in slot 0 gets no binding; one named by an unused `sampler_state` is dropped.
4. `SV_VertexID` is listed as a `TEXCOORD0` vertex input, so the draw throws without one.
5. `bool` parameters are typed `Int32`; `SetValue(bool)` and `GetValueBoolean` throw.
6. Parameter default values load as 0 (known, #9471).

## Runtime, seen with the validation layer

7. New render targets stay in `COLOR_ATTACHMENT_OPTIMAL` until first rendered to, but are sampled as
   `SHADER_READ_ONLY_OPTIMAL` (`VUID-vkCmdDraw-None-09600`). Cube faces likewise
   (`VUID-VkImageMemoryBarrier-oldLayout-01197`).
8. A render target disposed in the frame that used it has its image view destroyed while in use
   (`VUID-vkDestroyImageView-imageView-01026`).
9. `vkCmdBindDescriptorSets` is called with `descriptorSetCount` 0.
10. `GetBackBufferData` leaves the swapchain semaphores unbalanced (`pWaitSemaphores-03238`, `pSignalSemaphores-00067`,
    `pImageIndices-01430`).
11. `Texture2D.GetData` on a render target only flushes when the target was also sampled, so it returns old pixels
    after the first frame.
12. Rendering an environment cube map (six faces of a G-buffer, then a prefilter) ends in `VK_ERROR_DEVICE_LOST`.

From reading the code, not shown by a test: `MGVK_UpdateDescriptors` returns early when nothing is dirty without
writing its entry in `device->descriptorSets`, which can then hold another shader's set.

## DirectX 12

- A texture that is only read with `Load` fails the effect build: "Sample name is empty". Worked around by rewriting the `Load` to name a sampler.
- `ShaderProfile.DirectX12` reads DXC's reflection with regexes that fail on `name;; Offset` and on offsets of five or more digits, and parameters go missing. Worked around by replacing the two regexes by reflection.
- `MGG_GraphicsDevice_Draw*` adds a vertex binding's offset to the buffer address as bytes, not vertices times stride (`MGG_DX12.cpp`, `vbv.BufferLocation`). Instanced particles went missing. Worked around in `ParticleRenderModule`.
- There is no way to pass DXC options such as `/Gis`, and a `precise` vertex shader output fails in `DirectX12ShaderProfile.CreateShader` (`Substring`, start index -1).
- `CommandContext::GenerateMipmap` records the final transition to `PIXEL_SHADER_RESOURCE` but never sends it, so the texture stays in `COPY_DEST` (debug layer #527).
- The same function reads a cube map through a `Texture2D` view (GPU validation #940) and cannot fill its mips. Worked around: no generated mips on environment captures.
- Render targets are created `CREATE_NOT_ZEROED` and used before being cleared (#1422).
- Not yet traced to MonoGame: the crash in `weather`, and invalid values appearing after a few hundred frames.
