@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v3.5\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v3.5\csc.exe
set CSC4=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC4%" set CSC4=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set UIA=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\v3.0
if not exist "%UIA%\UIAutomationClient.dll" set UIA=%ProgramFiles%\Reference Assemblies\Microsoft\Framework\v3.0
if not exist "%UIA%\UIAutomationClient.dll" (
  echo UIAutomationClient.dll not found in Reference Assemblies\Microsoft\Framework\v3.0
  exit /b 1
)
echo [1/4] GeGeWu.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /win32icon:app.ico /out:GeGeWu.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll /r:System.Core.dll /r:WindowsBase.dll "/r:%UIA%\UIAutomationClient.dll" "/r:%UIA%\UIAutomationTypes.dll" ^
/resource:box_tools.html,box_tools.html ^
/resource:skins\season\season1.jpg,season1.jpg ^
/resource:skins\season\season2.jpg,season2.jpg ^
/resource:skins\season\season3.jpg,season3.jpg ^
/resource:skins\season\season4.jpg,season4.jpg ^
/resource:skins\pvz\lichun.png,pvz_lichun.png ^
/resource:skins\pvz\yushui.png,pvz_yushui.png ^
/resource:skins\pvz\jingzhe.png,pvz_jingzhe.png ^
/resource:skins\pvz\chunfen.png,pvz_chunfen.png ^
/resource:skins\pvz\qingming.png,pvz_qingming.png ^
/resource:skins\pvz\guyu.png,pvz_guyu.png ^
/resource:skins\pvz\lixia.png,pvz_lixia.png ^
/resource:skins\pvz\xiaoman.png,pvz_xiaoman.png ^
/resource:skins\pvz\mangzhong.png,pvz_mangzhong.png ^
/resource:skins\pvz\xiazhi.png,pvz_xiazhi.png ^
/resource:skins\pvz\xiaoshu.png,pvz_xiaoshu.png ^
/resource:skins\pvz\dashu.png,pvz_dashu.png ^
/resource:skins\pvz\liqiu.png,pvz_liqiu.png ^
/resource:skins\pvz\chushu.png,pvz_chushu.png ^
/resource:skins\pvz\bailu.png,pvz_bailu.png ^
/resource:skins\pvz\qiufen.png,pvz_qiufen.png ^
/resource:skins\pvz\hanlu.png,pvz_hanlu.png ^
/resource:skins\pvz\shuangjiang.png,pvz_shuangjiang.png ^
/resource:skins\pvz\lidong.png,pvz_lidong.png ^
/resource:skins\pvz\xiaoxue.png,pvz_xiaoxue.png ^
/resource:skins\pvz\daxue.png,pvz_daxue.png ^
/resource:skins\pvz\dongzhi.png,pvz_dongzhi.png ^
/resource:skins\pvz\xiaohan.png,pvz_xiaohan.png ^
/resource:skins\pvz\dahan.png,pvz_dahan.png ^
/resource:skins\levels_flower_v3\wisteria_96.png,lvl_wisteria.png ^
/resource:skins\levels_flower_v3\multiflora_96.png,lvl_multiflora.png ^
/resource:skins\levels_flower_v3\pomegranate_96.png,lvl_pomegranate.png ^
/resource:skins\levels_flower_v3\pear_96.png,lvl_pear.png ^
/resource:skins\levels_flower_v3\peach_96.png,lvl_peach.png ^
/resource:skins\levels_flower_v3\apricot_96.png,lvl_apricot.png ^
/resource:skins\levels_flower_v3\wintersweet_96.png,lvl_wintersweet.png ^
/resource:skins\levels_flower_v3\cotton_rose_96.png,lvl_cotton_rose.png ^
/resource:skins\levels_flower_v3\crape_myrtle_96.png,lvl_crape_myrtle.png ^
/resource:skins\levels_flower_v3\crabapple_96.png,lvl_crabapple.png ^
/resource:skins\levels_flower_v3\magnolia_96.png,lvl_magnolia.png ^
/resource:skins\levels_flower_v3\herb_peony_96.png,lvl_herb_peony.png ^
/resource:skins\levels_flower_v3\narcissus_96.png,lvl_narcissus.png ^
/resource:skins\levels_flower_v3\osmanthus_96.png,lvl_osmanthus.png ^
/resource:skins\levels_flower_v3\orchid_96.png,lvl_orchid.png ^
/resource:skins\levels_flower_v3\camellia_96.png,lvl_camellia.png ^
/resource:skins\levels_flower_v3\azalea_96.png,lvl_azalea.png ^
/resource:skins\levels_flower_v3\rose_96.png,lvl_rose.png ^
/resource:skins\levels_flower_v3\lotus_96.png,lvl_lotus.png ^
/resource:skins\levels_flower_v3\chrysanthemum_96.png,lvl_chrysanthemum.png ^
/resource:skins\levels_flower_v3\peony_96.png,lvl_peony.png ^
/resource:skins\levels_flower_v3\plum_96.png,lvl_plum.png ^
/resource:skins\levels_flower_v3\wisteria_small.png,lvls_wisteria.png ^
/resource:skins\levels_flower_v3\multiflora_small.png,lvls_multiflora.png ^
/resource:skins\levels_flower_v3\pomegranate_small.png,lvls_pomegranate.png ^
/resource:skins\levels_flower_v3\pear_small.png,lvls_pear.png ^
/resource:skins\levels_flower_v3\peach_small.png,lvls_peach.png ^
/resource:skins\levels_flower_v3\apricot_small.png,lvls_apricot.png ^
/resource:skins\levels_flower_v3\wintersweet_small.png,lvls_wintersweet.png ^
/resource:skins\levels_flower_v3\cotton_rose_small.png,lvls_cotton_rose.png ^
/resource:skins\levels_flower_v3\crape_myrtle_small.png,lvls_crape_myrtle.png ^
/resource:skins\levels_flower_v3\crabapple_small.png,lvls_crabapple.png ^
/resource:skins\levels_flower_v3\magnolia_small.png,lvls_magnolia.png ^
/resource:skins\levels_flower_v3\herb_peony_small.png,lvls_herb_peony.png ^
/resource:skins\levels_flower_v3\narcissus_small.png,lvls_narcissus.png ^
/resource:skins\levels_flower_v3\osmanthus_small.png,lvls_osmanthus.png ^
/resource:skins\levels_flower_v3\orchid_small.png,lvls_orchid.png ^
/resource:skins\levels_flower_v3\camellia_small.png,lvls_camellia.png ^
/resource:skins\levels_flower_v3\azalea_small.png,lvls_azalea.png ^
/resource:skins\levels_flower_v3\rose_small.png,lvls_rose.png ^
/resource:skins\levels_flower_v3\lotus_small.png,lvls_lotus.png ^
/resource:skins\levels_flower_v3\chrysanthemum_small.png,lvls_chrysanthemum.png ^
/resource:skins\levels_flower_v3\peony_small.png,lvls_peony.png ^
/resource:skins\levels_flower_v3\plum_small.png,lvls_plum.png ^
/resource:skins\guofeng\lichun.png,art_guofeng_lichun.png ^
/resource:skins\guofeng\yushui.png,art_guofeng_yushui.png ^
/resource:skins\guofeng\jingzhe.png,art_guofeng_jingzhe.png ^
/resource:skins\guofeng\chunfen.png,art_guofeng_chunfen.png ^
/resource:skins\guofeng\qingming.png,art_guofeng_qingming.png ^
/resource:skins\guofeng\guyu.png,art_guofeng_guyu.png ^
/resource:skins\guofeng\lixia.png,art_guofeng_lixia.png ^
/resource:skins\guofeng\xiaoman.png,art_guofeng_xiaoman.png ^
/resource:skins\guofeng\mangzhong.png,art_guofeng_mangzhong.png ^
/resource:skins\guofeng\xiazhi.png,art_guofeng_xiazhi.png ^
/resource:skins\guofeng\xiaoshu.png,art_guofeng_xiaoshu.png ^
/resource:skins\guofeng\dashu.png,art_guofeng_dashu.png ^
/resource:skins\guofeng\liqiu.png,art_guofeng_liqiu.png ^
/resource:skins\guofeng\chushu.png,art_guofeng_chushu.png ^
/resource:skins\guofeng\bailu.png,art_guofeng_bailu.png ^
/resource:skins\guofeng\qiufen.png,art_guofeng_qiufen.png ^
/resource:skins\guofeng\hanlu.png,art_guofeng_hanlu.png ^
/resource:skins\guofeng\shuangjiang.png,art_guofeng_shuangjiang.png ^
/resource:skins\guofeng\lidong.png,art_guofeng_lidong.png ^
/resource:skins\guofeng\xiaoxue.png,art_guofeng_xiaoxue.png ^
/resource:skins\guofeng\daxue.png,art_guofeng_daxue.png ^
/resource:skins\guofeng\dongzhi.png,art_guofeng_dongzhi.png ^
/resource:skins\guofeng\xiaohan.png,art_guofeng_xiaohan.png ^
/resource:skins\guofeng\dahan.png,art_guofeng_dahan.png ^
/resource:skins\cartoon\lichun.png,art_cartoon_lichun.png ^
/resource:skins\cartoon\yushui.png,art_cartoon_yushui.png ^
/resource:skins\cartoon\jingzhe.png,art_cartoon_jingzhe.png ^
/resource:skins\cartoon\chunfen.png,art_cartoon_chunfen.png ^
/resource:skins\cartoon\qingming.png,art_cartoon_qingming.png ^
/resource:skins\cartoon\guyu.png,art_cartoon_guyu.png ^
/resource:skins\cartoon\lixia.png,art_cartoon_lixia.png ^
/resource:skins\cartoon\xiaoman.png,art_cartoon_xiaoman.png ^
/resource:skins\cartoon\mangzhong.png,art_cartoon_mangzhong.png ^
/resource:skins\cartoon\xiazhi.png,art_cartoon_xiazhi.png ^
/resource:skins\cartoon\xiaoshu.png,art_cartoon_xiaoshu.png ^
/resource:skins\cartoon\dashu.png,art_cartoon_dashu.png ^
/resource:skins\cartoon\liqiu.png,art_cartoon_liqiu.png ^
/resource:skins\cartoon\chushu.png,art_cartoon_chushu.png ^
/resource:skins\cartoon\bailu.png,art_cartoon_bailu.png ^
/resource:skins\cartoon\qiufen.png,art_cartoon_qiufen.png ^
/resource:skins\cartoon\hanlu.png,art_cartoon_hanlu.png ^
/resource:skins\cartoon\shuangjiang.png,art_cartoon_shuangjiang.png ^
/resource:skins\cartoon\lidong.png,art_cartoon_lidong.png ^
/resource:skins\cartoon\xiaoxue.png,art_cartoon_xiaoxue.png ^
/resource:skins\cartoon\daxue.png,art_cartoon_daxue.png ^
/resource:skins\cartoon\dongzhi.png,art_cartoon_dongzhi.png ^
/resource:skins\cartoon\xiaohan.png,art_cartoon_xiaohan.png ^
/resource:skins\cartoon\dahan.png,art_cartoon_dahan.png ^
/resource:skins\guoman\lichun.png,art_guoman_lichun.png ^
/resource:skins\guoman\yushui.png,art_guoman_yushui.png ^
/resource:skins\guoman\jingzhe.png,art_guoman_jingzhe.png ^
/resource:skins\guoman\chunfen.png,art_guoman_chunfen.png ^
/resource:skins\guoman\qingming.png,art_guoman_qingming.png ^
/resource:skins\guoman\guyu.png,art_guoman_guyu.png ^
/resource:skins\guoman\lixia.png,art_guoman_lixia.png ^
/resource:skins\guoman\xiaoman.png,art_guoman_xiaoman.png ^
/resource:skins\guoman\mangzhong.png,art_guoman_mangzhong.png ^
/resource:skins\guoman\xiazhi.png,art_guoman_xiazhi.png ^
/resource:skins\guoman\xiaoshu.png,art_guoman_xiaoshu.png ^
/resource:skins\guoman\dashu.png,art_guoman_dashu.png ^
/resource:skins\guoman\liqiu.png,art_guoman_liqiu.png ^
/resource:skins\guoman\chushu.png,art_guoman_chushu.png ^
/resource:skins\guoman\bailu.png,art_guoman_bailu.png ^
/resource:skins\guoman\qiufen.png,art_guoman_qiufen.png ^
/resource:skins\guoman\hanlu.png,art_guoman_hanlu.png ^
/resource:skins\guoman\shuangjiang.png,art_guoman_shuangjiang.png ^
/resource:skins\guoman\lidong.png,art_guoman_lidong.png ^
/resource:skins\guoman\xiaoxue.png,art_guoman_xiaoxue.png ^
/resource:skins\guoman\daxue.png,art_guoman_daxue.png ^
/resource:skins\guoman\dongzhi.png,art_guoman_dongzhi.png ^
/resource:skins\guoman\xiaohan.png,art_guoman_xiaohan.png ^
/resource:skins\guoman\dahan.png,art_guoman_dahan.png ^
/resource:skins\film\lichun.png,art_film_lichun.png ^
/resource:skins\film\yushui.png,art_film_yushui.png ^
/resource:skins\film\jingzhe.png,art_film_jingzhe.png ^
/resource:skins\film\chunfen.png,art_film_chunfen.png ^
/resource:skins\film\qingming.png,art_film_qingming.png ^
/resource:skins\film\guyu.png,art_film_guyu.png ^
/resource:skins\film\lixia.png,art_film_lixia.png ^
/resource:skins\film\xiaoman.png,art_film_xiaoman.png ^
/resource:skins\film\mangzhong.png,art_film_mangzhong.png ^
/resource:skins\film\xiazhi.png,art_film_xiazhi.png ^
/resource:skins\film\xiaoshu.png,art_film_xiaoshu.png ^
/resource:skins\film\dashu.png,art_film_dashu.png ^
/resource:skins\film\liqiu.png,art_film_liqiu.png ^
/resource:skins\film\chushu.png,art_film_chushu.png ^
/resource:skins\film\bailu.png,art_film_bailu.png ^
/resource:skins\film\qiufen.png,art_film_qiufen.png ^
/resource:skins\film\hanlu.png,art_film_hanlu.png ^
/resource:skins\film\shuangjiang.png,art_film_shuangjiang.png ^
/resource:skins\film\lidong.png,art_film_lidong.png ^
/resource:skins\film\xiaoxue.png,art_film_xiaoxue.png ^
/resource:skins\film\daxue.png,art_film_daxue.png ^
/resource:skins\film\dongzhi.png,art_film_dongzhi.png ^
/resource:skins\film\xiaohan.png,art_film_xiaohan.png ^
/resource:skins\film\dahan.png,art_film_dahan.png ^
/resource:skins\avatar36\sheet.png,av36_sheet.png ^
/resource:skins\sysavatars\sheet.jpg,sys_sheet.jpg ^
/resource:skins\figures\male.png,fig_male.png ^
/resource:skins\figures\female.png,fig_female.png ^
/resource:skins\figures\male_full.png,fig_male_full.png ^
/resource:skins\figures\female_full.png,fig_female_full.png ^
/resource:skins\figures\group.png,fig_group.png ^
/resource:skins\figures\male_spring.png,fig_male_spring.png ^
/resource:skins\figures\male_summer.png,fig_male_summer.png ^
/resource:skins\figures\male_autumn.png,fig_male_autumn.png ^
/resource:skins\figures\male_winter.png,fig_male_winter.png ^
/resource:skins\figures\female_spring.png,fig_female_spring.png ^
/resource:skins\figures\female_summer.png,fig_female_summer.png ^
/resource:skins\figures\female_autumn.png,fig_female_autumn.png ^
/resource:skins\figures\female_winter.png,fig_female_winter.png ^
/resource:res\moli.wav,moli.wav ^
/resource:res\medal_personal.png,medal_personal.png ^
/resource:res\share_doc.png,share_doc.png ^
/resource:res\share_prog.png,share_prog.png ^
/resource:res\share_weather.png,share_weather.png ^
/resource:res\share_todo.png,share_todo.png ^
/resource:res\share_cs_users.png,share_cs_users.png ^
/resource:res\share_cs_chat.png,share_cs_chat.png ^
/resource:res\share_poster.png,share_poster.png ^
/resource:skins\zodiac_emoji\zd_00.png,zd_00.png ^
/resource:skins\zodiac_emoji\zd_01.png,zd_01.png ^
/resource:skins\zodiac_emoji\zd_02.png,zd_02.png ^
/resource:skins\zodiac_emoji\zd_03.png,zd_03.png ^
/resource:skins\zodiac_emoji\zd_04.png,zd_04.png ^
/resource:skins\zodiac_emoji\zd_05.png,zd_05.png ^
/resource:skins\zodiac_emoji\zd_06.png,zd_06.png ^
/resource:skins\zodiac_emoji\zd_07.png,zd_07.png ^
/resource:skins\zodiac_emoji\zd_08.png,zd_08.png ^
/resource:skins\zodiac_emoji\zd_09.png,zd_09.png ^
/resource:skins\zodiac_emoji\zd_10.png,zd_10.png ^
/resource:skins\zodiac_emoji\zd_11.png,zd_11.png ^
/resource:skins\zodiac_emoji\zd_12.png,zd_12.png ^
/resource:skins\zodiac_emoji\zd_13.png,zd_13.png ^
/resource:skins\zodiac_emoji\zd_14.png,zd_14.png ^
/resource:skins\zodiac_emoji\zd_15.png,zd_15.png ^
/resource:skins\zodiac_emoji\zd_16.png,zd_16.png ^
/resource:skins\zodiac_emoji\zd_17.png,zd_17.png ^
/resource:skins\zodiac_emoji\zd_18.png,zd_18.png ^
/resource:skins\zodiac_emoji\zd_19.png,zd_19.png ^
/resource:skins\zodiac_emoji\zd_20.png,zd_20.png ^
/resource:skins\zodiac_emoji\zd_21.png,zd_21.png ^
/resource:skins\zodiac_emoji\zd_22.png,zd_22.png ^
/resource:skins\zodiac_emoji\zd_23.png,zd_23.png ^
/resource:skins\zodiac_emoji\zd_24.png,zd_24.png ^
/resource:skins\zodiac_emoji\zd_25.png,zd_25.png ^
/resource:skins\zodiac_emoji\zd_26.png,zd_26.png ^
/resource:skins\zodiac_emoji\zd_27.png,zd_27.png ^
/resource:skins\zodiac_emoji\zd_28.png,zd_28.png ^
/resource:skins\zodiac_emoji\zd_29.png,zd_29.png ^
/resource:skins\zodiac_emoji\zd_30.png,zd_30.png ^
/resource:skins\zodiac_emoji\zd_31.png,zd_31.png ^
/resource:skins\zodiac_emoji\zd_32.png,zd_32.png ^
/resource:skins\zodiac_emoji\zd_33.png,zd_33.png ^
/resource:skins\zodiac_emoji\zd_34.png,zd_34.png ^
/resource:skins\zodiac_emoji\zd_35.png,zd_35.png ^
/resource:skins\zodiac_emoji\zd_36.png,zd_36.png ^
/resource:skins\zodiac_emoji\zd_37.png,zd_37.png ^
/resource:skins\zodiac_emoji\zd_38.png,zd_38.png ^
/resource:skins\zodiac_emoji\zd_39.png,zd_39.png ^
/resource:skins\zodiac_emoji\zd_40.png,zd_40.png ^
/resource:skins\zodiac_emoji\zd_41.png,zd_41.png ^
/resource:skins\zodiac_emoji\zd_42.png,zd_42.png ^
/resource:skins\zodiac_emoji\zd_43.png,zd_43.png ^
/resource:skins\zodiac_emoji\zd_44.png,zd_44.png ^
/resource:skins\zodiac_emoji\zd_45.png,zd_45.png ^
/resource:skins\zodiac_emoji\zd_46.png,zd_46.png ^
/resource:skins\zodiac_emoji\zd_47.png,zd_47.png ^
/resource:skins\festive_emoji\fd_00.png,fd_00.png ^
/resource:skins\festive_emoji\fd_01.png,fd_01.png ^
/resource:skins\festive_emoji\fd_02.png,fd_02.png ^
/resource:skins\festive_emoji\fd_03.png,fd_03.png ^
/resource:skins\festive_emoji\fd_04.png,fd_04.png ^
/resource:skins\festive_emoji\fd_05.png,fd_05.png ^
/resource:skins\festive_emoji\fd_06.png,fd_06.png ^
/resource:skins\festive_emoji\fd_07.png,fd_07.png ^
/resource:skins\festive_emoji\fd_08.png,fd_08.png ^
/resource:skins\festive_emoji\fd_09.png,fd_09.png ^
/resource:skins\festive_emoji\fd_10.png,fd_10.png ^
/resource:skins\festive_emoji\fd_11.png,fd_11.png ^
/resource:skins\festive_emoji\fd_12.png,fd_12.png ^
/resource:skins\festive_emoji\fd_13.png,fd_13.png ^
/resource:skins\festive_emoji\fd_14.png,fd_14.png ^
/resource:skins\festive_emoji\fd_15.png,fd_15.png ^
/resource:skins\festive_emoji\fd_16.png,fd_16.png ^
/resource:skins\festive_emoji\fd_17.png,fd_17.png ^
/resource:skins\festive_emoji\fd_18.png,fd_18.png ^
/resource:skins\festive_emoji\fd_19.png,fd_19.png ^
/resource:skins\festive_emoji\fd_20.png,fd_20.png ^
/resource:skins\festive_emoji\fd_21.png,fd_21.png ^
/resource:skins\festive_emoji\fd_22.png,fd_22.png ^
/resource:skins\festive_emoji\fd_23.png,fd_23.png ^
/resource:skins\festive_emoji\fd_24.png,fd_24.png ^
/resource:skins\festive_emoji\fd_25.png,fd_25.png ^
/resource:skins\festive_emoji\fd_26.png,fd_26.png ^
/resource:skins\festive_emoji\fd_27.png,fd_27.png ^
/resource:skins\festive_emoji\fd_28.png,fd_28.png ^
/resource:skins\festive_emoji\fd_29.png,fd_29.png ^
/resource:skins\festive_emoji\fd_04_closed.png,fd_04_closed.png ^
/resource:skins\festive_emoji\fd_04_openempty.png,fd_04_openempty.png ^
/resource:skins\festive_emoji\fd_04_apple.png,fd_04_apple.png ^
/resource:skins\festive_emoji\fd_09_empty.png,fd_09_empty.png ^
/resource:skins\festive_emoji\fd_09_gifts.png,fd_09_gifts.png ^
/resource:skins\festive_emoji\fd_04_front.png,fd_04_front.png ^
/resource:skins\festive_emoji\fd_09_front.png,fd_09_front.png ^
/resource:skins\festive_emoji\fd_00_base.png,fd_00_base.png ^
/resource:skins\festive_emoji\fd_00_arm.png,fd_00_arm.png ^
/resource:skins\festive_emoji\fd_29_base.png,fd_29_base.png ^
/resource:skins\festive_emoji\fd_29_burst1.png,fd_29_burst1.png ^
/resource:skins\festive_emoji\fd_29_burst2.png,fd_29_burst2.png ^
/resource:skins\festive_emoji\fd_03_base.png,fd_03_base.png ^
/resource:skins\festive_emoji\fd_03_steam.png,fd_03_steam.png ^
UserDataCodec.cs ConstAvatar.cs ChuanShu.cs DesktopGrids.cs Rewards.cs DownloadManager.cs BtEngine.cs Ed2kEngine.cs QrCode.cs Notes.cs GgDb.cs Logo.cs MusicPlayer.cs Reminders.cs CalendarData.cs WidgetStyle.cs Chrome.cs MsgBox.cs DayDetail.cs WeatherWidget.cs Island.cs AutoStart.cs
if errorlevel 1 goto err
echo [2/4] GeGeWuGuard.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /out:GeGeWuGuard.exe /r:System.dll /r:System.Core.dll GeGeWuGuard.cs
if errorlevel 1 goto err
echo [3/4] Uninstall.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /win32icon:app.ico /resource:app.ico,app.ico /out:Uninstall.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll Uninstall.cs AutoStart.cs
if errorlevel 1 goto err
echo [4/4] Setup.exe
"%CSC4%" /nologo /target:winexe /codepage:65001 /win32icon:app.ico /out:Setup.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll /resource:GeGeWu.exe,GeGeWu.exe /resource:GeGeWuGuard.exe,GeGeWuGuard.exe /resource:Uninstall.exe,Uninstall.exe /resource:app.ico,app.ico /resource:GeGeWu.exe.config,GeGeWu.exe.config /resource:GeGeWuGuard.exe.config,GeGeWuGuard.exe.config /resource:Uninstall.exe.config,Uninstall.exe.config /resource:eula.txt,eula.txt /resource:browser-extension\gege-magnet\manifest.json,ext_manifest.json /resource:browser-extension\gege-magnet\background.js,ext_background.js /resource:browser-extension\gege-magnet\popup.html,ext_popup.html /resource:browser-extension\gege-magnet\popup.js,ext_popup.js /resource:browser-extension\gege-magnet\welcome.html,ext_welcome.html /resource:browser-extension\gege-magnet\README.md,ext_README.md /resource:browser-extension\gege-magnet\icons\icon16.png,ext_icon16.png /resource:browser-extension\gege-magnet\icons\icon48.png,ext_icon48.png /resource:browser-extension\gege-magnet\icons\icon128.png,ext_icon128.png Logo.cs Setup.cs UserDataCodec.cs AutoStart.cs
if errorlevel 1 goto err
if not exist release mkdir release
copy /Y Setup.exe release\GeGeWu.exe >nul
if errorlevel 1 goto err
echo [Win7] Setup35.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /win32icon:app.ico /out:Setup35.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll /resource:GeGeWu.exe,GeGeWu.exe /resource:GeGeWuGuard.exe,GeGeWuGuard.exe /resource:Uninstall.exe,Uninstall.exe /resource:app.ico,app.ico /resource:GeGeWu.exe.config,GeGeWu.exe.config /resource:GeGeWuGuard.exe.config,GeGeWuGuard.exe.config /resource:Uninstall.exe.config,Uninstall.exe.config /resource:eula.txt,eula.txt /resource:browser-extension\gege-magnet\manifest.json,ext_manifest.json /resource:browser-extension\gege-magnet\background.js,ext_background.js /resource:browser-extension\gege-magnet\popup.html,ext_popup.html /resource:browser-extension\gege-magnet\popup.js,ext_popup.js /resource:browser-extension\gege-magnet\welcome.html,ext_welcome.html /resource:browser-extension\gege-magnet\README.md,ext_README.md /resource:browser-extension\gege-magnet\icons\icon16.png,ext_icon16.png /resource:browser-extension\gege-magnet\icons\icon48.png,ext_icon48.png /resource:browser-extension\gege-magnet\icons\icon128.png,ext_icon128.png Logo.cs Setup.cs UserDataCodec.cs AutoStart.cs
if errorlevel 1 goto err
copy /Y Setup35.exe release\GeGeWu-Win7.exe >nul
if errorlevel 1 goto err
echo.
echo Release: release\GeGeWu.exe (Win10/11, .NET 4.x built in)
echo Release: release\GeGeWu-Win7.exe (Win7 SP1, .NET 3.5 built in)
echo Build OK
exit /b 0
:err
echo Build FAILED
exit /b 1