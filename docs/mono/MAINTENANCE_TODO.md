# 维护待办

- [ ] **核实 DisabledSortMenu 旧合约的 mods-only 保留原位断言。** 原断言：mods-only preserve action applies and retains container pose。在 3.17.69 正式版（工坊清单 4301555393649421150、DLL SHA-256 1D9A9F03FF74AB7846ADECB5AFDF3F220CA473ADAD9A19984177D0C8AA94B13E）上已复现失败。后续分别核对右键菜单的 mods-only 调用、保留物标记和最终姿态，判明是旧布局预期过时，还是有实际行为问题。调查前不改断言、不改金标；3.17.70 未处理这一项。
