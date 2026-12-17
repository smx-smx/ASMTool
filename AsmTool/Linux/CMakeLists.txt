find_package(PkgConfig QUIET)
if(PkgConfig_FOUND)
	pkg_check_modules(PCI QUIET libpci)
endif()

add_library(AsmIoLinux SHARED
	AsmIOLinux.c
)

if(PCI_FOUND)
	target_include_directories(AsmIoLinux PRIVATE ${PCI_INCLUDE_DIRS})
	target_link_directories(AsmIoLinux PRIVATE ${PCI_LIBRARY_DIRS})
	target_link_libraries(AsmIoLinux PRIVATE ${PCI_LIBRARIES})
else()
	find_library(PCI_LIBRARY pci REQUIRED)
	target_link_libraries(AsmIoLinux PRIVATE ${PCI_LIBRARY})
endif()
