cmake_minimum_required ( VERSION 3.10 FATAL_ERROR )
list(INSERT CMAKE_MODULE_PATH 0 "${CMAKE_SOURCE_DIR}/cmake")
find_package(Dotnet 2.0 REQUIRED)

project(AsmTool NONE)

set(target_platform "")
if(WIN32)
	# required for asmdll interop
	set(target_platform PLATFORM x86)
endif()

set(build_config "")
if(CMAKE_BUILD_TYPE)
	set(build_config CONFIG ${CMAKE_BUILD_TYPE})
endif()

ADD_DOTNET(${CMAKE_SOURCE_DIR}/AsmTool/AsmTool.csproj
	${target_platform}
	${build_config}
	TARGET_NAME AsmTool_proj
)

enable_testing()
TEST_DOTNET(${CMAKE_SOURCE_DIR}/AsmTool.Tests/AsmTool.Tests.csproj)

set(asmtool_out_dir "${CMAKE_BINARY_DIR}/AsmTool/net8.0")

if(UNIX)
	enable_language(C)
	add_subdirectory(AsmTool/Linux)
	add_custom_target(stage_native_lib ALL
		COMMAND ${CMAKE_COMMAND} -E copy_if_different
			$<TARGET_FILE:AsmIoLinux>
			${asmtool_out_dir}/$<TARGET_FILE_NAME:AsmIoLinux>
		DEPENDS AsmIoLinux AsmTool_proj
		COMMENT "Copying native library next to AsmTool..."
	)
endif()

include(FindSevenZip)
execute_process(
	COMMAND git rev-parse HEAD
	WORKING_DIRECTORY ${CMAKE_SOURCE_DIR}
	OUTPUT_VARIABLE head_sha
)
string(SUBSTRING "${head_sha}" 0 10 build_shorthash)

set(file_list
	${asmtool_out_dir}/*
)

add_custom_target(create_zip
	COMMENT "Compressing..."
	COMMAND ${SEVENZIP_BIN} a
		${CMAKE_BINARY_DIR}/AsmTool-${build_shorthash}.zip
		${file_list}
)
add_dependencies(create_zip AsmTool_proj)
if(UNIX)
	add_dependencies(create_zip stage_native_lib)
endif()

add_custom_target(main ALL)
add_dependencies(main create_zip)
if(UNIX)
	add_dependencies(main stage_native_lib)
endif()
