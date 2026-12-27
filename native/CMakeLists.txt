# The native library of BeingAliveLanguage on GeoSharPlus 2.
#
# Build and test with `cmake --preset macos`, `cmake --build --preset macos` and
# `ctest --preset macos`. Use the `windows` preset on Windows.
cmake_minimum_required(VERSION 3.21)

include(${CMAKE_CURRENT_LIST_DIR}/../core/cpp/cmake/GspNative.cmake)

project(BalNative LANGUAGES CXX)
enable_testing()

gsp_add_native(BalNative
  SOURCES
    src/bal_sample_elimination.cpp)

if(MSVC)
  target_compile_options(BalNative PRIVATE /fp:strict)
elseif(CMAKE_CXX_COMPILER_ID MATCHES "Clang")
  target_compile_options(BalNative PRIVATE -ffp-contract=off)
endif()
