# Quest APK additional notices

StereoKit v0.3.11 native and managed dependencies are based on the [tagged source](https://github.com/StereoKit/StereoKit/tree/v0.3.11) and [CMake dependency pins](https://github.com/StereoKit/StereoKit/blob/v0.3.11/CMakeLists.txt).
The source headers under [StereoKitC/libraries](https://github.com/StereoKit/StereoKit/tree/v0.3.11/StereoKitC/libraries) provide the cgltf/jsmn, QOI, stb, sokol_time, miniaudio notices. Aileron's embedded TrueType name table says `No Rights Reserved.` and identifies Sora Sagano; [CC0 font record](https://fontsource.org/fonts/aileron/about).

- [StereoKit LICENSE](https://github.com/StereoKit/StereoKit/blob/v0.3.11/LICENSE)
- [sk_gpu v2025.6.27](https://github.com/StereoKit/sk_gpu/blob/v2025.6.27/LICENSE)
- [ReactPhysics3D 0.9.1 license at StereoKit pin](https://github.com/DanielChappuis/reactphysics3d/blob/17dd22e677ed861b0d4ece0c00a7e3cb503cc2f0/LICENSE)
- [meshoptimizer 0.20 license at StereoKit pin](https://github.com/zeux/meshoptimizer/blob/c21d3be6ddf627f8ca852ba4b6db9903b0557858/LICENSE.md)
- [OpenXR-SDK 1.0.34 license at StereoKit pin](https://github.com/KhronosGroup/OpenXR-SDK/blob/288d3a7ebc1ad959f62d51da75baa3d27438c499/LICENSE), [license policy](https://github.com/KhronosGroup/OpenXR-SDK/blob/288d3a7ebc1ad959f62d51da75baa3d27438c499/COPYING.adoc), [jnipp](https://github.com/KhronosGroup/OpenXR-SDK/blob/288d3a7ebc1ad959f62d51da75baa3d27438c499/src/external/jnipp/LICENSE), [JsonCpp](https://github.com/KhronosGroup/OpenXR-SDK/blob/288d3a7ebc1ad959f62d51da75baa3d27438c499/src/external/jsoncpp/LICENSE).
- [Basis Universal 1.16.4 at StereoKit pin](https://github.com/BinomialLLC/basis_universal/tree/900e40fb5d2502927360fe2f31762bdbb624455f), [Apache license](https://github.com/BinomialLLC/basis_universal/blob/900e40fb5d2502927360fe2f31762bdbb624455f/LICENSE), [bundled Zstandard license](https://github.com/BinomialLLC/basis_universal/blob/900e40fb5d2502927360fe2f31762bdbb624455f/zstd/LICENSE).

The build also collects the exact NuGet notice files, local Android/.NET runtime notices, and an APK inventory. The native source list is conservative: a dependency may not be linked in the Android configuration. Review the actual APK, runtime pack versions and any additional native dependencies; add missing version-specific texts to this directory before publishing. Never assume the list is a complete software bill of materials.
