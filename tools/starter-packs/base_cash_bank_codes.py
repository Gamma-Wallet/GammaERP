"""
Cash desk and bank property codes (the founder, 2026-12-22): their required Currency and Account properties get codes, CURRENCY and ACCOUNT, so
Claude and imports can give them by code (before, only their English names worked). Nothing in the engine reads them by code or name: the
account a cash desk or bank holds is found by its lookup on the chart. Only the Code column changes. Like base_property_codes.py it patches the
base and every built pack's CostCenterTypeInfo.json in place (no rebuild, so AL keeps its own rows); then run make_update.py.
"""
import base_property_codes as shared

shared.CODES = {
    'cost_center_type_info:5': 'CURRENCY',
    'cost_center_type_info:6': 'CURRENCY',
    'cost_center_type_info:21': 'ACCOUNT',
    'cost_center_type_info:22': 'ACCOUNT',
}
shared.EXPECTED = {
    'cost_center_type_info:5': 'Currency',
    'cost_center_type_info:6': 'Currency',
    'cost_center_type_info:21': 'Account',
    'cost_center_type_info:22': 'Account',
}

if __name__ == '__main__':
    shared.build()
