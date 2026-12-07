from PIL import Image
src=Image.open('../../art_promo/shots/07-ledger-audit.png').convert('RGB')
def cover(im,w,h):
    s=max(w/im.size[0],h/im.size[1]);im=im.resize((int(im.size[0]*s),int(im.size[1]*s)),Image.LANCZOS)
    return im.crop(((im.size[0]-w)//2,(im.size[1]-h)//2,(im.size[0]-w)//2+w,(im.size[1]-h)//2+h))
boxes=[(145,268,425,130),(145,236,425,130),(160,246,400,122)]
sheet=Image.new('RGB',(552,180*3+16),(8,8,8))
for i,b in enumerate(boxes):
    im=src.crop((b[0],b[1],b[0]+b[2],b[1]+b[3]))
    sheet.paste(cover(im,552,180),(0,i*(180+8)))
sheet.save('_check/ledger_probe.png')
print('ok')