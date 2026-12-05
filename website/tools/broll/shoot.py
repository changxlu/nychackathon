import os, sys, asyncio
from playwright.async_api import async_playwright
clip=sys.argv[1]; n=int(sys.argv[2]); case=sys.argv[3] if len(sys.argv)>3 else 'case_001'
async def main():
    async with async_playwright() as p:
        b=await p.chromium.launch(executable_path=os.environ.get('CHROME', 'google-chrome'),args=['--no-sandbox','--use-angle=swiftshader','--enable-unsafe-swiftshader','--ignore-gpu-blocklist'])
        pg=await b.new_page(viewport={'width':1280,'height':720})
        pg.on('console',lambda m:print('C',m.text)); pg.on('pageerror',lambda e:print('E',e))
        await pg.goto(f'http://localhost:8091/index.html?case={case}')
        await pg.wait_for_function('window.ready===true',timeout=120000)
        print(await pg.evaluate('window.info'))
        for i in range(n):
            await pg.evaluate(f'window.frame("{clip}",{i/n})')
            await pg.screenshot(path=f'frames/{clip}_{i:04d}.png')
        await b.close()
asyncio.run(main())
