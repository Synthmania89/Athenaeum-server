<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Seasons

The holidays of the year drop by your library, without a sound.

<img src="../../docs/images/seasons.webp" alt="The home page at Christmas">

- **Something falls**: snow, petals, leaves, hearts, stars, confetti, pages. Slowly, and never many at a time.
- **It gathers on things.** The covers, the boxes, the player: small piles grow on top of them, different on each. Point at a cover and a
  little falls off. Boxes that other plugins draw are recognised too.
- **A garland under the bar**, and a hat for the owl of the logo.
- **A small scene in the corner**, with an owl that blinks and lights that take turns. It steps aside when the mouse comes near or the page
  scrolls, and clicks go through it.
- **A word** on the first visit: *Merry Christmas, Maya!*

<img src="../../docs/images/seasons-feasts.webp" alt="Six holidays, side by side">

## Yours to choose

In the side menu, **Holidays**. Each person has their own.

- **Turn each holiday on or off**, and say how many days before and after it stays.
- **Put up now** shows one at once, whatever the date, until you take it down.
- **Your own dates**: a birthday, the day you met, the release of the next volume. They come back every year, with the look you give them.
- **What shows**: what falls and how much, the piles, the garland, the hat, the scene, its size and its corner. Each has its own switch.
- **For everyone** (administrators): what people see until they choose for themselves. You can also keep that choice for yourself; they can
  still turn everything off.

<img src="../../docs/images/seasons-page.webp" alt="The page of the plugin">

## Which holidays, and when

| | |
|---|---|
| Nearly everywhere | New Year, Valentine's Day, Easter, World Book Day, Halloween, Christmas |
| Around the world | Lunar New Year, Holi, St Patrick's Day, Nowruz, Eid al-Fitr, Eid al-Adha, Tanabata, Mid-Autumn Festival, Day of the Dead, Diwali, Hanukkah (one more candle each evening), Kwanzaa, Thanksgiving, Orthodox Christmas and Easter |
| National days | Quebec, Canada, United States, Mexico, Brazil, France, Belgium, Switzerland, Germany, Spain, Italy, Portugal, India |
| Seasons, off until you want them | Winter snow, cherry blossom, autumn leaves |

The holidays of your country come with the days around them. The others are greeted on their own day, when none of yours is on. Your country is
guessed from the clock of your device, on your device; you can choose another.

When two meet, the day itself comes before the days around it, and yours before those from elsewhere.

Dates that follow the moon are worked out beforehand: until 2045 for most, until 2035 for Holi and Diwali. For the two Eids they are those of the
Umm al-Qura calendar: where the moon is watched, it can be a day later.

## Light on its feet

- **The server does nothing.** It hands out one script, one style sheet and one picture, which the browser keeps, and remembers the choice made for
  everyone.
- One canvas, some thirty small pictures, thirty images a second at most. It stops when the page is hidden, and after ten minutes without a
  hand on the mouse or the keyboard.
- It watches itself: a device that has trouble keeping up gets half of it, then none. A laptop that is nearly empty gets none either.
- Nothing in the readers. In the administration, only the garland and the hat.
- Who asks their system for less motion gets the piles and the scene, and nothing that moves.

## For the curious

- `data-no-seasons` on an element keeps the piles off it and off what it holds.
- In the console of the browser, `Athenaeum.seasons.day('2027-02-06')` shows that day, and `Athenaeum.seasons.day()` comes back to today.
- The scenes are drawn by [art/scenes.js](art/scenes.js), in the glass of the owls of Athenaeum, and exported by [art/export.py](art/export.py).
- A holiday is missing, or a date is wrong? One line in [web/feasts.js](web/feasts.js) is enough: [tell us](https://github.com/Synthmania89/athenaeum-server/issues), or send it.
