@echo off
cd /d "%~dp0"
if not exist macans.ico (echo ERROR: macans.ico is not in this folder & goto end)
for %%g in (heart rocket bear beer box rose cake bouquet champagne trophy ring diamond cat moon panda unicorn crown dragon clover candy donut balloon cookie icecream fox frog cactus pumpkin guitar gamepad backpack ghost octopus robot alien crystal mask lion car saturn phoenix skull) do if not exist gift_%%g.png (echo ERROR: gift_%%g.png is not in this folder & goto end)
if not exist Auth.cs (echo ERROR: Auth.cs is not in this folder & goto end)
if not exist Gifts.cs (echo ERROR: Gifts.cs is not in this folder & goto end)
findstr /c:"macans" Messenger.cs >nul || (echo ERROR: Messenger.cs is OLD. Replace it with the new one. & goto end)
taskkill /f /im Messenger.exe >nul 2>&1
taskkill /f /im macans.exe >nul 2>&1
> Config.cs echo static class Config { public const string Server = "https://messenger-server-6bg4.onrender.com"; }
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
for %%d in ("%CSC%") do set WPF=%%~dpdWPF
"%CSC%" /nologo /lib:"%WPF%" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:WindowsFormsIntegration.dll /r:System.Xaml.dll /codepage:65001 /target:winexe /out:macans.exe /win32icon:macans.ico /resource:macans.ico,macans.ico /resource:gift_clover.png,gift_clover.png /resource:gift_candy.png,gift_candy.png /resource:gift_donut.png,gift_donut.png /resource:gift_balloon.png,gift_balloon.png /resource:gift_cookie.png,gift_cookie.png /resource:gift_icecream.png,gift_icecream.png /resource:gift_fox.png,gift_fox.png /resource:gift_frog.png,gift_frog.png /resource:gift_cactus.png,gift_cactus.png /resource:gift_pumpkin.png,gift_pumpkin.png /resource:gift_guitar.png,gift_guitar.png /resource:gift_gamepad.png,gift_gamepad.png /resource:gift_backpack.png,gift_backpack.png /resource:gift_ghost.png,gift_ghost.png /resource:gift_octopus.png,gift_octopus.png /resource:gift_robot.png,gift_robot.png /resource:gift_alien.png,gift_alien.png /resource:gift_crystal.png,gift_crystal.png /resource:gift_mask.png,gift_mask.png /resource:gift_lion.png,gift_lion.png /resource:gift_car.png,gift_car.png /resource:gift_saturn.png,gift_saturn.png /resource:gift_phoenix.png,gift_phoenix.png /resource:gift_skull.png,gift_skull.png /resource:bg0.png,bg0.png /resource:bg1.png,bg1.png /resource:bg2.png,bg2.png /resource:gift_heart.png,gift_heart.png /resource:gift_cat.png,gift_cat.png /resource:gift_moon.png,gift_moon.png /resource:gift_panda.png,gift_panda.png /resource:gift_unicorn.png,gift_unicorn.png /resource:gift_crown.png,gift_crown.png /resource:gift_dragon.png,gift_dragon.png /resource:gift_rocket.png,gift_rocket.png /resource:gift_bear.png,gift_bear.png /resource:gift_beer.png,gift_beer.png /resource:gift_box.png,gift_box.png /resource:gift_rose.png,gift_rose.png /resource:gift_cake.png,gift_cake.png /resource:gift_bouquet.png,gift_bouquet.png /resource:gift_champagne.png,gift_champagne.png /resource:gift_trophy.png,gift_trophy.png /resource:gift_ring.png,gift_ring.png /resource:gift_diamond.png,gift_diamond.png /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll Messenger.cs Gifts.cs Menus.cs Stories.cs Auth.cs Extras.cs Rooms.cs Config.cs > errors.txt 2>&1
set RESULT=%ERRORLEVEL%
type errors.txt
if not "%RESULT%"=="0" (echo BUILD FAILED - send errors.txt & goto end)
if exist Messenger.exe del Messenger.exe
echo OK: macans.exe
start "" macans.exe
:end
pause
