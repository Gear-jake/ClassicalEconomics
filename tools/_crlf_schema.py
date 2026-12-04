import os
root = r'E:/code/new/工程/wb/ClassicalEconomics'
p = os.path.join(root, 'Core/SaveSchema.cs')
s = open(p, encoding='utf-8-sig').read().replace('\r\n', '\n')
open(p, 'w', encoding='utf-8', newline='\r\n').write(s)
print('crlf ok')