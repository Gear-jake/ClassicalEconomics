import os
root = r'E:/code/new/工程/wb/ClassicalEconomics'
spots = [('UI/CityPanelWindow.cs', 668), ('Core/Industry/Factory.cs', 111), ('Core/Telemetry/EconomyObservation.cs', 43), ('Core/Patches/PatchTaxFlow.cs', 164), ('Core/Patches/PatchTaxFlow.cs', 170), ('Core/Religion/ReligionEngine.cs', 200), ('Core/Religion/ReligionEngine.cs', 241)]
for rel, ln in spots:
    p = os.path.join(root, rel)
    lines = open(p, encoding='utf-8-sig').read().split('\n')
    print('==', rel, ln)
    for i in range(max(0, ln - 3), min(len(lines), ln + 2)):
        print(i + 1, '|', lines[i][:150])