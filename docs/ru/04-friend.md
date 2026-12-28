# Как поставить все напарнику

У обоих должно быть одно и то же, до версии. Вот самый короткий путь.

## Что отправить другу

1. **Файл профиля.** В r2modman выбери профиль `DuoArsenal` → **Settings** → **Export profile** → **As a file**. Получится файл
   `DuoArsenal_….r2z`. Экспорт кодом (**As a code**) тоже есть, но у него предел 20 МБ, файл надежнее.
2. **Наш пак.** `SLoSkady-DuoArsenal-<версия>.zip` со страницы
   [Releases](https://github.com/SLoSkady/GTFO-GetToFixOnline/releases). Экспорт профиля наш пак **не переносит**: его нет на Thunderstore.

## Что делает друг

1. r2modman → игра GTFO → окно профилей → **Import / Update** → **From file** → файл `.r2z`.
2. Появится список модов. Внизу r2modman напишет, что `SLoSkady-DuoArsenal` не найден на Thunderstore: так и должно быть.
   Поставить галочку **I understand that some of the mods won't be imported** → **Import** → **Import new profile** → название профиля.
3. Выбрать новый профиль → **Settings** → **Import local mod** → **Select file** → наш zip. Имя, автор и версия заполнятся сами →
   **Import local mod**.
4. Запускать кнопкой **Start modded**. Первый запуск дольше обычного и требует интернета: BepInEx готовит свои файлы. Это один раз.

Запускать игру дважды из-за новых турелей и мин **не нужно**: пак сам отдает их настройки моду ETC. Проверено на профиле,
собранном с нуля так же, как он соберется у друга.

## Как убедиться, что у вас одинаково

После запуска игры у каждого в профиле есть файл `BepInEx\LogOutput.log` (r2modman → **Settings** → **Data and profile folders** →
**Profile folder**). В нем строка:

```
[Message:DuoArsenal] DuoArsenal 0.11.0, data xxxxxxxx
```

Версия и восемь символов после `data` должны совпасть до знака. Если нет, у кого-то старый zip.

## Когда выйдет новая версия пака

Обоим скачать новый zip и снова сделать Import local mod: старая версия заменится сама. По одному не обновляйтесь.

## Полный список модов

<!-- mods:start -->
| Мод | Версия | Заметка |
|---|---|---|
| Amorously / [AmorLib](https://thunderstore.io/c/gtfo/p/Amorously/AmorLib/) | 1.4.0 |  |
| AuriRex / [AllVanity](https://thunderstore.io/c/gtfo/p/AuriRex/AllVanity/) | 1.2.1 |  |
| AuriRex / [Clonesoft_Json](https://thunderstore.io/c/gtfo/p/AuriRex/Clonesoft_Json/) | 13.0.0 |  |
| BepInEx / [BepInExPack_GTFO](https://thunderstore.io/c/gtfo/p/BepInEx/BepInExPack_GTFO/) | 3.2.4 |  |
| DacreDOLOLO / [WeaponStatShower](https://thunderstore.io/c/gtfo/p/DacreDOLOLO/WeaponStatShower/) | 1.4.0 |  |
| dakkhuza / [MTFO](https://thunderstore.io/c/gtfo/p/dakkhuza/MTFO/) | 4.6.3 |  |
| Dex / [Tweaker](https://thunderstore.io/c/gtfo/p/Dex/Tweaker/) | 1.9.2 |  |
| Dinorush / [AccurateCrosshair](https://thunderstore.io/c/gtfo/p/Dinorush/AccurateCrosshair/) | 1.5.1 |  |
| Dinorush / [BetterMeleeHitbox](https://thunderstore.io/c/gtfo/p/Dinorush/BetterMeleeHitbox/) | 1.1.0 | добавлен на этапе 1 |
| Dinorush / [EnemyAnimationFix](https://thunderstore.io/c/gtfo/p/Dinorush/EnemyAnimationFix/) | 1.6.2 |  |
| Dinorush / [ExtraToolCustomization](https://thunderstore.io/c/gtfo/p/Dinorush/ExtraToolCustomization/) | 1.7.2 |  |
| Dinorush / [ExtraWeaponCustomization](https://thunderstore.io/c/gtfo/p/Dinorush/ExtraWeaponCustomization/) | 4.15.9 |  |
| Dinorush / [MeleeSwingCustomization](https://thunderstore.io/c/gtfo/p/Dinorush/MeleeSwingCustomization/) | 1.4.3 | добавлен на этапе 1 |
| Dinorush / [ModifierAPI](https://thunderstore.io/c/gtfo/p/Dinorush/ModifierAPI/) | 1.3.2 |  |
| Dinorush / [OptionalNetworkAPI](https://thunderstore.io/c/gtfo/p/Dinorush/OptionalNetworkAPI/) | 1.3.4 |  |
| Dinorush / [ToolBugFix](https://thunderstore.io/c/gtfo/p/Dinorush/ToolBugFix/) | 1.1.0 |  |
| donan3967 / [donan3967_melee_pack](https://thunderstore.io/c/gtfo/p/donan3967/donan3967_melee_pack/) | 1.0.0 |  |
| easternunit100 / [BetterBots](https://thunderstore.io/c/gtfo/p/easternunit100/BetterBots/) | 0.2.7 | выключен, другу можно не ставить |
| easternunit100 / [ChatterReborn](https://thunderstore.io/c/gtfo/p/easternunit100/ChatterReborn/) | 0.4.1 |  |
| food / [PlayerSync](https://thunderstore.io/c/gtfo/p/food/PlayerSync/) | 1.1.2 |  |
| food / [Spectate](https://thunderstore.io/c/gtfo/p/food/Spectate/) | 1.7.3 |  |
| Frog / [GearPartCustomization](https://thunderstore.io/c/gtfo/p/Frog/GearPartCustomization/) | 1.3.3 |  |
| Frog / [SilencedWeapons](https://thunderstore.io/c/gtfo/p/Frog/SilencedWeapons/) | 1.1.5 |  |
| GTFOModding / [GTFO_API](https://thunderstore.io/c/gtfo/p/GTFOModding/GTFO_API/) | 0.6.1 |  |
| GTFOModding / [RunAndGun](https://thunderstore.io/c/gtfo/p/GTFOModding/RunAndGun/) | 1.0.1 |  |
| Hikaria / [InLevelCarryOnBack](https://thunderstore.io/c/gtfo/p/Hikaria/InLevelCarryOnBack/) | 1.0.2 |  |
| Hikaria / [ReceiveAmmoGiveFix](https://thunderstore.io/c/gtfo/p/Hikaria/ReceiveAmmoGiveFix/) | 1.1.0 |  |
| hirnukuono / [NoSway](https://thunderstore.io/c/gtfo/p/hirnukuono/NoSway/) | 0.0.1 |  |
| Localia / [DeadBodyFix](https://thunderstore.io/c/gtfo/p/Localia/DeadBodyFix/) | 3.0.0 | добавлен на этапе 1 |
| Localia / [LocaliaCore](https://thunderstore.io/c/gtfo/p/Localia/LocaliaCore/) | 3.0.0 |  |
| Localia / [ModList](https://thunderstore.io/c/gtfo/p/Localia/ModList/) | 3.0.0 |  |
| Localia / [PacksHelper](https://thunderstore.io/c/gtfo/p/Localia/PacksHelper/) | 3.1.4 |  |
| Localia / [PingEverything](https://thunderstore.io/c/gtfo/p/Localia/PingEverything/) | 3.0.1 |  |
| orbitalviolet / [ThloatereGearMod](https://thunderstore.io/c/gtfo/p/orbitalviolet/ThloatereGearMod/) | 5.55.55 | выключен, другу можно не ставить |
| randomuserhi / [DamageSync](https://thunderstore.io/c/gtfo/p/randomuserhi/DamageSync/) | 0.0.7 |  |
| randomuserhi / [DMRReloadFix](https://thunderstore.io/c/gtfo/p/randomuserhi/DMRReloadFix/) | 0.0.6 |  |
| randomuserhi / [KillIndicatorFix](https://thunderstore.io/c/gtfo/p/randomuserhi/KillIndicatorFix/) | 0.2.1 |  |
| randomuserhi / [ShooterBugFix](https://thunderstore.io/c/gtfo/p/randomuserhi/ShooterBugFix/) | 0.0.5 | добавлен на этапе 1 |
| Shadsterwolf / [BrighterLights](https://thunderstore.io/c/gtfo/p/Shadsterwolf/BrighterLights/) | 1.1.0 | выключен, другу можно не ставить |
| SLoSkady / DuoArsenal | 0.11.0 | **наш пак, ставится из zip** |
| Talcazzar / [ColorEquipment](https://thunderstore.io/c/gtfo/p/Talcazzar/ColorEquipment/) | 1.0.0 |  |
| tru0067 / [PierceBugFix](https://thunderstore.io/c/gtfo/p/tru0067/PierceBugFix/) | 1.2.2 |  |
| W33B / [Arsenality](https://thunderstore.io/c/gtfo/p/W33B/Arsenality/) | 1.0.7 |  |
<!-- mods:end -->
