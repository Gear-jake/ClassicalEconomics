p = r'E:/code/new/工程/wb/ClassicalEconomics/errors.txt'
b = open(p, 'rb').read()
for enc in ('utf-16', 'utf-8', 'gbk'):
    try:
        t = b.decode(enc)
        print('ENC', enc)
        print(t[:800])
        break
    except Exception as e:
        print('fail', enc, e)