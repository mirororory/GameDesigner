# 刃场战斗音效与素材署名

游戏中的战斗音效由下列录音裁切、变速、均衡和分层制成。游戏库保留 71 段单声道短音。新版调整了尖锐的弹丸击木、枪械入位与胶质音，延续录音中的材质差异。

## 必须保留的署名

**Gunshot Sounds © 2009 Vincent Sevedge（Tabasco）**。来自 [OpenGameArt · Gunshot Sounds](https://opengameart.org/content/gunshot-sounds)。`sounds.zip` 内的 `creativecommons.txt` 将声音标为 [Creative Commons Attribution 3.0 Unported](https://creativecommons.org/licenses/by/3.0/)，因此按该署名许可使用。采用片段为 `cz.wav` 和 `sks.wav`，裁切出独立发声，进行变速、均衡、淡入淡出、电平调整，并与下列 CC0 机械和环境声混合，用在 `PistolShot`、`MachineShot` 及包含这些音效的录像和试听中。

## 其他素材

下列录音的相应页面标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。

| 作者 | 使用的原始录音 | 用途 |
| --- | --- | --- |
| Joseph Sardin / LaSonothèque / BigSoundBank | [Sword Through the Air #0128](https://bigsoundbank.com/sword-through-the-air-s0128.html)、[Whoosh #3 #1795](https://bigsoundbank.com/whoosh-3-s1795.html)、[Whoosh #8 #1801](https://bigsoundbank.com/whoosh-8-s1801.html)、[Whoosh #10 #1798](https://bigsoundbank.com/whoosh-10-s1798.html) | 横斩、竖劈、快刺、剑气、旋风和史莱姆冲撞的真实物体破风 |
| Joseph Sardin / LaSonothèque / BigSoundBank | [Straw, suction #1 #1244](https://bigsoundbank.com/straw-suction-1-s1244.html)、[Splash, Small #1 #1529](https://bigsoundbank.com/splash-small-1-s1529.html) | 胶质弹起、蓄势、喷吐、飞散和死亡的水气层 |
| Joseph Sardin / LaSonothèque / BigSoundBank | [Gun, loading #4 #1991](https://bigsoundbank.com/gun-loading-4-s1991.html)、[Pistol, Cocking #4 #1987](https://bigsoundbank.com/pistol-cocking-4-s1987.html)、[Punch #9 #2464](https://bigsoundbank.com/punch-9-s2464.html)、[Rifle: Shot #2 #2854](https://bigsoundbank.com/rifle-shot-2-s2854.html) | 枪械机械、实录打击、低频声体和砸地 |
| Independent.nu（qubodup 上传） | [35 wooden cracks/hits/destructions](https://opengameart.org/content/35-wooden-crackshitsdestructions)、[8 wet squish, slurp impacts](https://opengameart.org/content/8-wet-squish-slurp-impacts) | 木桩轻重命中、弹丸打木、湿黏冲击和史莱姆死亡 |
| SpringySpringo | [Gun reload sounds](https://opengameart.org/content/gun-reload-sounds)，`gunreload1.wav`、`assaultriflereload1_0.wav`、`shotguncock_0.wav` | 手枪和机枪拆匣、送匣、归位的 Foley |

## 工程与试听

- Unity 使用 `Assets/Resources/CombatAudio` 下的处理成品。`Tools/build_combat_audio.py` 记录每个实际使用的片段、素材时码和处理参数。工程中无需原始素材，也不用安装 FFmpeg 即可运行。
- 重新制作时将原始文件按脚本中的名称备齐，运行 `python Tools/build_combat_audio.py Logs/CombatAudioSource Assets/Resources/CombatAudio Logs/CombatAudio-Reel.wav`。此命令需要本机 FFmpeg 或 `imageio_ffmpeg` 提供的 FFmpeg。
- 可用 `--reference <旧版素材目录> --comparison <对比文件.wav>` 生成同响度对照。对照文件第 0 秒起为旧版，第 18 秒起为新版。
- 样音从 0 秒起播放横斩与木桩、竖劈、快刺、剑气和旋风落地。约 6 秒为手枪与换弹，8.5 秒为机枪六连发，11.5 秒起为史莱姆起跳、冲撞、着弹、吐球和死亡。

## 关卡配乐和环境底声

`HillsAtDawn`、`StoneAndRain` 和 `CourtyardAir` 是本项目原创声轨。两首音乐采用稀疏的毡槌钢琴音色与轻拨弦，另有独立的微风环境层。声音由 `Tools/build_level_soundscape.py` 合成，未使用外部音乐片段。可运行 `python Tools/build_level_soundscape.py Assets/Resources/LevelAudio` 重新生成 60.8 秒的立体声循环。
