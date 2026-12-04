"""녹슨 제재소 배경 검수 이미지 (계획서 §3.3) -> Docs/RustMill/review/

    uv run --offline --no-project --with pillow python Tools/MapArt/rustmill_review.py

layers.png          레이어 5장을 따로, 4배 (투명은 분홍)
compare.png         Forest / Neighborhood / RustMill 합성 화면을 같은 배율(2배)로 위아래
with_characters.png RustMill 위에 이든(64px 기본, PPU 22 = 맵 픽셀 절반)과 볼트(Idle 72x56, PPU 11, 크기 0.9)를 실제 비율로
"""
import os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
REVIEW = os.path.join(ROOT, 'Docs', 'RustMill', 'review')
LAYERS = os.path.join(REVIEW, 'layers')
FOREST = os.path.join(ROOT, 'Assets', '!Map', '#1_Forest')
HOOD = os.path.join(ROOT, 'Assets', '!Map', '#5_Neighborhood')
GROUND = 95


def load(path):
    return Image.open(path).convert('RGBA')


def composite(paths):
    out = Image.new('RGBA', load(paths[0]).size, (0, 0, 0, 255))
    for p in paths: out.alpha_composite(load(p))
    return out


def label(im, text, scale):
    big = im.resize((im.width * scale, im.height * scale), Image.NEAREST)
    sheet = Image.new('RGBA', (big.width, big.height + 14), (20, 20, 20, 255))
    ImageDraw.Draw(sheet).text((4, 1), text, fill=(230, 230, 230, 255))
    sheet.paste(big, (0, 14))
    return sheet


def stack(images, gap=6):
    w = max(i.width for i in images)
    out = Image.new('RGBA', (w, sum(i.height for i in images) + gap * (len(images) - 1)), (0, 0, 0, 255))
    y = 0
    for i in images:
        out.paste(i, (0, y)); y += i.height + gap
    return out


def sepia(im, tint=(198, 170, 136)):
    r, g, b, a = im.split()
    return Image.merge('RGBA', [c.point(lambda v, t=t: v * t // 255) for c, t in zip((r, g, b), tint)] + [a])


def frame(sheet_path, w, h, index=0):
    sheet = load(sheet_path)
    return sheet.crop((index * w, sheet.height - h, index * w + w, sheet.height))


def stand(canvas, sprite, x, scale, flip=False):
    sprite = sprite.resize((max(1, round(sprite.width * scale)), max(1, round(sprite.height * scale))), Image.NEAREST)
    if flip: sprite = sprite.transpose(Image.FLIP_LEFT_RIGHT)
    box = sprite.getbbox()
    canvas.alpha_composite(sprite, (int(x - sprite.width / 2), GROUND - box[3]))


def main():
    rust = [os.path.join(LAYERS, f'#8_L{n}.png') for n in (5, 4, 3, 2)] + [
        os.path.join(LAYERS, '#8_Flag.png'), os.path.join(LAYERS, '#8_L1.png')]
    names = ['#8_L1 front #171717', '#8_L2 near #2D2D2D', '#8_L3 mid #6B6B6B', '#8_L4 far-mid #AEAEAE', '#8_L5 sky #878787 + dither']
    shown = []
    for n, name in zip((1, 2, 3, 4, 5), names):
        im = load(os.path.join(LAYERS, f'#8_L{n}.png'))
        bg = Image.new('RGBA', im.size, (255, 0, 255, 255)); bg.alpha_composite(im)
        shown.append(label(bg, name, 4))
    stack(shown).convert('RGB').save(os.path.join(REVIEW, 'layers.png'))

    forest = composite([os.path.join(FOREST, f'#1_Layer{n}.png') for n in (5, 4, 3, 2, 1)])
    hood = composite([os.path.join(HOOD, f'#5_{n}.png') for n in ('BG', 'Far', 'Near', 'Default', 'FG')])
    mill = composite(rust)
    stack([label(forest, '#1 Forest (designer)', 2), label(hood, '#5 Neighborhood (designer)', 2),
           label(mill, '#8 RustMill (new, crimson flag cloth only)', 2),
           label(sepia(mill), '#8 RustMill, rough stand-in for the sepia scene light', 2)]
          ).convert('RGB').save(os.path.join(REVIEW, 'compare.png'))

    scene = mill.copy()
    ethan = frame(os.path.join(ROOT, 'Assets', '!Animation', 'Player', 'SpriteSheet', 'Non_Cloak', '64px_Upscale', '64px_Idle.png'), 64, 64)
    volt = frame(os.path.join(ROOT, 'Assets', '!Animation', 'GangLieutenant', 'SpriteSheet', 'GangLieutenant_Idle.png'), 72, 56)
    stand(scene, ethan, 130, .5)
    stand(scene, volt, 300, .9, flip=True)
    stand(scene, volt, 540, .9, flip=True)
    label(scene, 'Ethan (x130)  Volt in the arena (x300) and at the mill door (x540)', 3).convert('RGB').save(
        os.path.join(REVIEW, 'with_characters.png'))
    print('->', REVIEW)


if __name__ == '__main__':
    main()
