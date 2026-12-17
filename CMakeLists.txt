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
if(SEVENZIP_FOUND)
	execute_process(
		COMMAND git rev-parse --short=10 HEAD
		WORKING_DIRECTORY ${CMAKE_SOURCE_DIR}
		OUTPUT_VARIABLE build_shorthash
		OUTPUT_STRIP_TRAILING_WHITESPACE
		RESULT_VARIABLE git_rc
		ERROR_QUIET
	)
	if(NOT git_rc EQUAL 0 OR "${build_shorthash}" STREQUAL "")
		set(build_shorthash "local")
	endif()

	if(WIN32)
		set(build_platform "windows")
	elseif(APPLE)
		set(build_platform "macos")
	else()
		set(build_platform "linux")
	endif()
	set(zip_file "${CMAKE_BINARY_DIR}/AsmTool-${build_shorthash}_${build_platform}.zip")

	add_custom_target(create_zip
		COMMENT "Compressing..."
		COMMAND ${CMAKE_COMMAND} -E rm -f ${zip_file}
		COMMAND ${SEVENZIP_BIN} a
			${zip_file}
			${asmtool_out_dir}/*
	)
	add_dependencies(create_zip AsmTool_proj)
	if(UNIX)
		add_dependencies(create_zip stage_native_lib)
	endif()
endif()

add_custom_target(main ALL)
add_dependencies(main AsmTool_proj)
if(UNIX)
	add_dependencies(main stage_native_lib)
endif()
if(SEVENZIP_FOUND)
	add_dependencies(main create_zip)
endif()
