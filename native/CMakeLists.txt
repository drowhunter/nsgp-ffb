cmake_minimum_required(VERSION 3.20)
project(NsgpDirectInput LANGUAGES CXX)
add_library(NsgpDirectInput SHARED bridge.cpp)
target_compile_features(NsgpDirectInput PRIVATE cxx_std_17)
target_compile_definitions(NsgpDirectInput PRIVATE UNICODE _UNICODE DIRECTINPUT_VERSION=0x0800 NOMINMAX)
target_link_libraries(NsgpDirectInput PRIVATE dinput8 dxguid ole32 cfgmgr32)
set_property(TARGET NsgpDirectInput PROPERTY MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

