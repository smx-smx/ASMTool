/**
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 */
#define _POSIX_C_SOURCE 200809L
#include <stdio.h>
#include <stdlib.h>
#include <stdint.h>
#include <time.h>
#include <pci/pci.h>

typedef unsigned int uint;
typedef unsigned char byte;

#define ASM_REG_REGSEL 0xF8
#define ASM_REG_REGDAT_IN 0xFC
#define ASM_REG_REGDAT_OUT1 0xF0
#define ASM_REG_REGDAT_OUT2 0xF4
#define ASM_REG_CTRL 0xE0

#define DPRINTF(fmt, ...) \
	fprintf(stderr, "[%s:%d] " fmt, __func__, __LINE__, ##__VA_ARGS__)

struct PciDeviceEntry {
    uint32_t domain;
    uint32_t bus;
    uint32_t dev;
    uint32_t func;
    uint16_t vendor_id;
    uint16_t device_id;
};

struct PciAddr {
    uint32_t bus;
    uint32_t dev;
    uint32_t func;
};

struct AsmPacket {
    struct PciAddr addr;
    uint32_t data1;
    uint32_t data2;
    uint8_t unk[24];
};

// read is not exclusive
#define READ_BIT_FLAG 1
// write is exclusive
#define WRITE_BIT_FLAG 2

#define WAIT_TIMEOUT_MS 3000
#define WAIT_FF_LIMIT 10

static struct pci_access *pacc = NULL;

uint UnloadAsmIODriver(){
    if(pacc){
        pci_cleanup(pacc);
        pacc = NULL;
    }
    return 1;
}

void __attribute__((destructor)) dtor(){
    UnloadAsmIODriver();
}

uint LoadAsmIODriver(){
    if(!pacc){
        pacc = pci_alloc();
        if(!pacc){
            return 0;
        }
        pci_init(pacc);
    }
    return 1;
}

int PCI_Enumerate_Devices(struct PciDeviceEntry *entries, uint max_entries){
    struct pci_access *scan_pacc = pci_alloc();
    if(!scan_pacc){
        return -1;
    }
    pci_init(scan_pacc);
    pci_scan_bus(scan_pacc);

    uint count = 0;
    for(struct pci_dev *d = scan_pacc->devices; d != NULL; d = d->next){
        pci_fill_info(d, PCI_FILL_IDENT);
        if(entries && count < max_entries){
            entries[count].domain = (uint32_t)d->domain;
            entries[count].bus = d->bus;
            entries[count].dev = d->dev;
            entries[count].func = d->func;
            entries[count].vendor_id = d->vendor_id;
            entries[count].device_id = d->device_id;
        }
        count++;
    }

    pci_cleanup(scan_pacc);
    return (int)count;
}

uint32_t PCI_Read_DWORD(uint domain, uint bus, uint dev, uint func, uint offset){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    uint32_t val = pci_read_long(pdev, offset);
    pci_free_dev(pdev);
    return val;
}

byte PCI_Read_BYTE(uint domain, uint bus, uint dev, uint func, uint offset){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    byte val = pci_read_byte(pdev, offset);
    pci_free_dev(pdev);
    return val;
}

int PCI_Write_BYTE(uint domain, uint bus, uint dev, uint func, uint offset, byte value){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    int ok = pci_write_byte(pdev, offset, value);
    pci_free_dev(pdev);
    return ok ? 0 : -1;
}

int PCI_Write_DWORD(uint domain, uint bus, uint dev, uint func, uint offset, uint32_t value){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    int ok = pci_write_long(pdev, offset, value);
    pci_free_dev(pdev);
    return ok ? 0 : -1;
}

static uint64_t monotonic_ms(void){
    struct timespec ts;
    if(clock_gettime(CLOCK_MONOTONIC, &ts) != 0){
        return 0;
    }
    return (uint64_t)ts.tv_sec * 1000ULL + (uint64_t)(ts.tv_nsec / 1000000L);
}

static int wait_ctrl_flag(struct pci_dev *pdev, byte mask, int expect_set){
    int ff_count = 0;
    uint64_t start_ms = monotonic_ms();

    for(;;){
        byte flag = pci_read_byte(pdev, ASM_REG_CTRL);
        if(flag == 0xFF){
            if(++ff_count > WAIT_FF_LIMIT){
                return -2;
            }
            continue;
        }

        if(((flag & mask) != 0) == expect_set){
            byte confirm = pci_read_byte(pdev, ASM_REG_CTRL);
            if(confirm == 0xFF){
                if(++ff_count > WAIT_FF_LIMIT){
                    return -2;
                }
                continue;
            }
            if(((confirm & mask) != 0) == expect_set){
                return 0;
            }
        }

        if(monotonic_ms() - start_ms >= WAIT_TIMEOUT_MS){
            return -1;
        }
    }
}

static int wait_read_ready_dev(struct pci_dev *pdev){
    return wait_ctrl_flag(pdev, READ_BIT_FLAG, 1);
}

int Wait_Read_Ready(uint domain, uint bus, uint dev, uint func){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    int rc = wait_read_ready_dev(pdev);
    pci_free_dev(pdev);
    return rc;
}

static int wait_write_ready_dev(struct pci_dev *pdev){
    return wait_ctrl_flag(pdev, WRITE_BIT_FLAG, 0);
}

int Wait_Write_Ready(uint domain, uint bus, uint dev, uint func){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }
    int rc = wait_write_ready_dev(pdev);
    pci_free_dev(pdev);
    return rc;
}

static uint32_t ComputeInternalRegister(byte b0, byte b1, byte b2){
    return (0
        | (b2 << 16)
        | (b1 << 8)
        | b0
    );
}

int ReadCMD(
    uint domain, uint bus, uint dev, uint func, struct AsmPacket *outPacket
){
    if(!pacc || !outPacket){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }

    outPacket->data1 = pci_read_long(pdev, ASM_REG_REGDAT_OUT1);
    outPacket->data2 = pci_read_long(pdev, ASM_REG_REGDAT_OUT2);
    int ok = pci_write_byte(pdev, ASM_REG_CTRL, READ_BIT_FLAG);
    pci_free_dev(pdev);
    return ok ? 0 : -1;
}

static inline int __attribute__((always_inline)) AsmCmd(
    struct pci_dev *pdev,
    uint reg, uint data, uint type
){
    if(!pci_write_long(pdev, ASM_REG_REGSEL, reg)) return -1;
    if(!pci_write_long(pdev, ASM_REG_REGDAT_IN, data)) return -1;
    if(!pci_write_byte(pdev, ASM_REG_CTRL, type)) return -1;
    return 0;
}

int WriteCmdALL(
    uint domain, uint bus, uint dev, uint func,
    uint cmd_reg_b0, uint cmd_reg_b1, uint cmd_reg_b2,
    uint cmd_dat0, uint cmd_dat1, uint cmd_dat2
){
    if(!pacc){
        return -1;
    }
    struct pci_dev *pdev = pci_get_dev(pacc, (int)domain, (int)bus, (int)dev, (int)func);
    if(!pdev){
        return -1;
    }

    uint32_t reg = ComputeInternalRegister(
        (byte)cmd_reg_b0, (byte)cmd_reg_b1, (byte)cmd_reg_b2
    );

    int rc;
    if((rc = wait_write_ready_dev(pdev)) < 0){
        DPRINTF("Wait_Write_Ready failed! (rc=%d)\n", rc);
        pci_free_dev(pdev);
        return rc;
    }

    if((rc = AsmCmd(pdev, reg, cmd_dat0, WRITE_BIT_FLAG)) < 0){
        pci_free_dev(pdev);
        return rc;
    }

    if((rc = wait_write_ready_dev(pdev)) < 0){
        DPRINTF("Wait_Write_Ready failed (awaiting first command)! (rc=%d)\n", rc);
        pci_free_dev(pdev);
        return rc;
    }

    rc = AsmCmd(pdev, cmd_dat1, cmd_dat2, WRITE_BIT_FLAG);
    pci_free_dev(pdev);
    return rc;
}
