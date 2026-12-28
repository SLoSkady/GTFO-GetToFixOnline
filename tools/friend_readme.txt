GTFO: моды для игры вдвоём, DuoArsenal {version}

Что в архиве:
  DuoArsenal.r2z                    список из {mods} модов, r2modman скачает их сам ({size} МБ)
  {pack}    наш пак: пушки, гаджеты, фикс ударов сквозь стены


УСТАНОВКА, минут десять

1. Распакуй этот архив в любую папку.
   Файл {pack} внутри распаковывать НЕ надо.

2. Поставь программу r2modman, если её ещё нет:
   https://github.com/ebkr/r2modmanPlus/releases/latest
   На странице нужен файл r2modman-Setup-....exe

3. Открой r2modman, найди игру GTFO и нажми Select game.
   Если спросит магазин, выбери Steam.

4. На экране Profile selection нажми:
   Import / Update -> From file -> выбери файл DuoArsenal.r2z -> Import -> Import new profile -> имя DuoArsenal -> Create
   Моды скачаются сами. Программу в это время не закрывай.

5. Выбери в списке профиль DuoArsenal и нажми Select.

6. Слева Settings -> Import local mod -> Select file -> выбери {pack}
   Поля заполнятся сами. Нажми Import local mod.

7. Слева нажми Start modded. Запускай игру всегда так: из Steam она запустится без модов.
   Первый запуск дольше обычного, и нужен интернет. Вместе с игрой откроется чёрное окно с текстом.
   Так и должно быть, не закрывай его.


ВСЁ ЛИ ВСТАЛО

В лобби среди пушек должны появиться новые, например Köning AMR 82 и Krieger GL6.

Для игры вдвоём сверьте версию. Она в файле LogOutput.log:
   r2modman -> Settings -> Data and profile folders -> Profile folder -> папка BepInEx
Открой его Блокнотом и найди строку:
   DuoArsenal {version}, data {data}
У обоих она должна совпасть до знака.


ВАЖНО

- Моды по одному не обновляй и кнопку обновления всех не жми: версии у нас должны быть одинаковыми.
- Твои старые профили не изменятся, этот живёт отдельно.


ЧТО ПОТЕСТИТЬ

Одному, на уровне R1A1:
- Новые пушки, ближний бой и инструменты: всё ли видно, нормально ли выглядит и стреляет.
- Звук выстрелов: вживую его ещё никто не слышал. Важнее всего гранатомёт Krieger GL6
  и бесшумные Drekker Stille 9 и Kovac Strela.
- Дай гиганту замахнуться и забеги за угол: сквозь стену урона быть не должно.

Как пользоваться гаджетами:
https://github.com/SLoSkady/GTFO-GetToFixOnline/blob/main/docs/ru/03-gadgets.md
Полный чек-лист на двоих:
https://github.com/SLoSkady/GTFO-GetToFixOnline/blob/main/docs/ru/05-testing.md


ЕСЛИ ЧТО-ТО НЕ ТАК

Пришли файл LogOutput.log и напиши, что делал в этот момент.
