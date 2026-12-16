"""KiCad project file (.kicad_pro) and library tables for a generated board."""
from __future__ import annotations

import json
import os

# Conservative rules that suit hobby PCB fabs (JLCPCB, PCBWay, OSH Park, ...) with margin.
RULES = {
    "min_clearance": 0.2,
    "min_track_width": 0.2,
    "min_via_diameter": 0.6,
    "min_via_annular_width": 0.13,
    "min_through_hole_diameter": 0.3,
    "min_hole_clearance": 0.25,
    "min_hole_to_hole": 0.5,
    "min_copper_edge_clearance": 0.5,
    "min_silk_clearance": 0.0,
    "min_text_height": 0.8,
    "min_text_thickness": 0.12,
    "min_connection": 0.0,
    "min_resolved_spokes": 2,
    "max_error": 0.005,
    "allow_blind_buried_vias": False,
    "allow_microvias": False,
    "use_height_for_length_calcs": True,
}


def netclass(name, track, clearance, via, drill, priority):
    return {
        "bus_width": 12, "clearance": clearance, "diff_pair_gap": 0.25, "diff_pair_via_gap": 0.25,
        "diff_pair_width": 0.2, "line_style": 0, "microvia_diameter": 0.3, "microvia_drill": 0.1,
        "name": name, "pcb_color": "rgba(0, 0, 0, 0.000)", "priority": priority,
        "schematic_color": "rgba(0, 0, 0, 0.000)", "track_width": track, "via_diameter": via,
        "via_drill": drill, "wire_width": 6,
    }


def write_project(folder: str, name: str, power_nets: list[str]):
    pro = {
        "board": {
            "design_settings": {
                "defaults": {
                    "board_outline_line_width": 0.1, "copper_line_width": 0.2, "copper_text_size_h": 1.5,
                    "copper_text_size_v": 1.5, "copper_text_thickness": 0.3, "other_line_width": 0.15,
                    "silk_line_width": 0.15, "silk_text_size_h": 1.0, "silk_text_size_v": 1.0,
                    "silk_text_thickness": 0.15,
                },
                "rules": RULES,
                "rule_severities": {
                    # Silkscreen that touches pads is clipped by the fab; don't fail the check on it.
                    "silk_overlap": "ignore", "silk_over_copper": "ignore", "silk_edge_clearance": "ignore",
                    "text_height": "warning", "text_thickness": "warning",
                    "lib_footprint_issues": "ignore", "lib_footprint_mismatch": "ignore",
                },
                "track_widths": [0.0, 0.3, 0.6],
                "via_dimensions": [{"diameter": 0.0, "drill": 0.0}, {"diameter": 0.7, "drill": 0.35}],
            },
        },
        "boards": [],
        "erc": {"erc_exclusions": [], "meta": {"version": 0}, "rule_severities": {}},
        "libraries": {"pinned_footprint_libs": [], "pinned_symbol_libs": []},
        "meta": {"filename": f"{name}.kicad_pro", "version": 3},
        "net_settings": {
            "classes": [
                netclass("Default", 0.3, 0.2, 0.7, 0.35, 2147483647),
                netclass("Power", 0.6, 0.25, 0.8, 0.4, 0),
            ],
            "meta": {"version": 4},
            "net_colors": None,
            "netclass_assignments": None,
            "netclass_patterns": [{"netclass": "Power", "pattern": n} for n in power_nets],
        },
        "pcbnew": {"last_paths": {}, "page_layout_descr_file": ""},
        "schematic": {"legacy_lib_dir": "", "legacy_lib_list": []},
        "sheets": [],
        "text_variables": {},
    }
    with open(os.path.join(folder, f"{name}.kicad_pro"), "w") as f:
        json.dump(pro, f, indent=2)
        f.write("\n")
    with open(os.path.join(folder, f"{name}.kicad_dru"), "w") as f:
        # GND pads sit in pours on both layers, so one spoke per layer is enough when
        # nearby tracks block the others.
        f.write('(version 1)\n(rule "GND thermal spokes"\n\t(condition "A.NetName == \'GND\'")\n'
                '\t(constraint min_resolved_spokes 1))\n')
    with open(os.path.join(folder, "sym-lib-table"), "w") as f:
        f.write('(sym_lib_table\n\t(version 7)\n\t(lib (name "CockpitLightBridge") (type "KiCad") '
                '(uri "${KIPRJMOD}/../../library/CockpitLightBridge.kicad_sym") (options "") '
                '(descr "Cockpit Light Bridge parts (DM13A)"))\n)\n')
