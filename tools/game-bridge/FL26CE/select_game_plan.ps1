# Sets the pad side's game plan in the game's own menus (match menu -> "План игры" -> "Готовые тактики" -> "Действия при атаке" /
# "Действия при защите") from the game_plan object of squad.json. Dot-sourced by run_match.ps1 after select_formation.ps1, whose
# Read-Heading, Read-FocusedTab and Wait-Heading it uses (with run_match's Send-Keys and Read-Region). The game has to be at the
# MATCH MENU, and is back there afterwards. Every setting is read back off the screen. Screens: HANDOFF_GAME_PLAN.md, section 6.
#   Set-GamePlan -Side home|away -Plan <game_plan>   -> '' when everything was set, otherwise what went wrong
#   Set-KickOffFocus                                 -> $true when the match menu's kick-off tile is in focus
# The advanced instructions (plan.advanced) are not set yet.

# each page's rows in the game's order: the plan's field, the row's label, and the OCR pattern of each value ($null = a 1-10 bar)
$script:planPages = @(
  @{ Name = 'attack'; Row = 1; Heading = 'атак'; Settings = @(
      @{ Key = 'attacking_style';  Label = 'стил';     Values = @{ counter = 'контратак'; possession = 'контроль' } }
      @{ Key = 'build_up';         Label = 'наращ';    Values = @{ long = 'длинн'; short = 'коротк' } }
      @{ Key = 'attacking_area';   Label = 'зона';     Values = @{ wide = 'широт'; centre = 'центр' } }
      @{ Key = 'positioning';      Label = 'выбор';    Values = @{ maintain = 'позициям'; flexible = 'гибк' } }
      @{ Key = 'support_range';    Label = 'расст';    Values = $null }) }
  @{ Name = 'defence'; Row = 2; Heading = 'защит'; Settings = @(
      @{ Key = 'defensive_style';  Label = 'стил';     Values = @{ frontline_pressure = 'высок'; all_out_defence = 'тотальн' } }
      @{ Key = 'containment_area'; Label = 'сдерж';    Values = @{ middle = 'центр'; wings = 'широт' } }
      @{ Key = 'pressuring';       Label = 'прессинг'; Values = @{ aggressive = 'агресс'; conservative = 'осторож' } }
      @{ Key = 'defensive_line';   Label = 'лини';     Values = $null }
      @{ Key = 'compactness';      Label = 'компакт';  Values = $null }) }
)
# the pad side's panel is the right half for the away side (the coordinates here) and the left half, 720 px over, for the home side
$script:planDx = 0

# the list shows four rows, 35 px apart; $row is the visible row 0..3
function Read-PlanLabel([string]$shot, [int]$row) { Read-Region $shot (825 + $script:planDx) (678 + 35 * $row) 340 35 $false 'ru' }
function Read-PlanValue([string]$shot, [int]$row) { Read-Region $shot (1185 + $script:planDx) (678 + 35 * $row) 290 35 $false 'ru' }
# the number of lit segments of a row's 1-10 bar
function Read-PlanBar([string]$shot, [int]$row) {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try {
    $s = $bmp.Width / 1600.0; $lit = 0
    for ($i = 0; $i -lt 10; $i++) {
      $c = $bmp.GetPixel([int]((1217 + $script:planDx + 24.8 * $i) * $s), [int]((799 - 35 * (3 - $row)) * $s))
      if ($c.G -gt 110 -and $c.R -lt 100) { $lit++ }
    }
    return $lit
  } finally { $bmp.Dispose() }
}
# the entry in focus is written in red; returns the visible row 0..3 of it, or -1
function Find-PlanCursor([string]$shot) {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try {
    $s = $bmp.Width / 1600.0
    for ($row = 0; $row -lt 4; $row++) {
      $red = 0
      for ($x = 835; $x -lt 1100; $x += 2) {
        for ($y = 688; $y -lt 704; $y += 2) {
          $c = $bmp.GetPixel([int](($x + $script:planDx) * $s), [int](($y + 35 * $row) * $s))
          if ($c.R -gt 90 -and $c.G -lt 60 -and $c.B -lt 60) { $red++ }
        }
      }
      if ($red -ge 8) { return $row }
    }
    return -1
  } finally { $bmp.Dispose() }
}
function Get-Repeat([string]$key, [int]$n) { (1..$n | ForEach-Object { $key }) -join ',' }

# The match menu's tile in focus, wherever it is in the row: the row does not always centre it (after a Left it stays second).
# The tile in focus is the one with red text.
function Read-FocusedTile([string]$shot) {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  $best = -1; $most = 7
  try {
    $s = $bmp.Width / 1600.0
    $lefts = 95, 383, 670, 958, 1245
    for ($t = 0; $t -lt $lefts.Count; $t++) {
      $red = 0
      for ($x = $lefts[$t] + 20; $x -lt $lefts[$t] + 242; $x += 2) {
        for ($y = 770; $y -lt 790; $y += 2) {
          $c = $bmp.GetPixel([int]($x * $s), [int]($y * $s))
          if ($c.R -gt 90 -and $c.G -lt 60 -and $c.B -lt 60) { $red++ }
        }
      }
      if ($red -gt $most) { $most = $red; $best = $t }
    }
  } finally { $bmp.Dispose() }
  if ($best -lt 0) { return '' }
  Read-Region $shot (@(95, 383, 670, 958, 1245)[$best] + 8) 760 246 40 $false 'ru'
}

# Esc as long as a game plan screen is up. Never Esc on the match menu itself: that goes back to the team selection.
function Exit-GamePlan {
  for ($i = 0; $i -lt 6; $i++) {
    $shot = Send-Keys '' 800
    if ((Read-Heading $shot) -notmatch '(?i)план|игры|готов|тактик|действ|атак|защит|дополн|стил|смен|схем') { return }
    $null = Send-Keys 'Esc' 2200
  }
}

# puts the focus on the match menu's "Розыгрыш мяча" tile, so the next Enter kicks off (coming back from the game plan it is not)
function Set-KickOffFocus {
  $shot = Send-Keys '' 600
  foreach ($key in 'Left', 'Right') {
    for ($i = 0; $i -lt 8; $i++) {
      if ((Read-FocusedTile $shot) -match '(?i)розыгр|мяча') { return $true }
      $shot = Send-Keys $key 800
    }
  }
  return $false
}

# sets one row, the cursor already on it; '' or what went wrong
function Set-PlanRow($setting, $target, [int]$row) {
  $shot = Send-Keys '' 500
  $label = Read-PlanLabel $shot $row
  if ($label -notmatch "(?i)$($setting.Label)") { return "$($setting.Key): the row reads '$label'" }
  if ((Find-PlanCursor $shot) -ne $row) { return "$($setting.Key): the cursor is not on its row" }
  if ($null -eq $setting.Values) {
    $want = [math]::Max(1, [math]::Min(10, [int]$target))
    $have = Read-PlanBar $shot $row
    if ($have -lt 1) { return "$($setting.Key): the bar could not be read" }
    if ($have -ne $want) {
      $key = if ($want -gt $have) { 'Right' } else { 'Left' }
      $null = Send-Keys (Get-Repeat $key ([math]::Abs($want - $have))) 200
      $have = Read-PlanBar (Send-Keys '' 700) $row
    }
    if ($have -ne $want) { return "$($setting.Key): the bar shows $have, not $want" }
    return ''
  }
  $pattern = $setting.Values[[string]$target]
  if (-not $pattern) { return "$($setting.Key): unknown value '$target'" }
  # two values a setting: one of Right and Left reaches the other one
  foreach ($key in '', 'Right', 'Left') {
    if ($key) { $null = Send-Keys $key 900; $shot = Send-Keys '' 400 }
    $value = Read-PlanValue $shot $row
    if ($value -match "(?i)$pattern") { return '' }
  }
  return "$($setting.Key): could not set '$target', the row reads '$value'"
}

function Set-GamePlan([string]$Side, $Plan) {
  $pages = @($script:planPages | Where-Object { $page = $_; @($page.Settings | Where-Object { $null -ne $Plan.($_.Key) }).Count })
  if (-not $pages.Count) { return '' }
  $script:planDx = if ($Side -eq 'home') { -720 } else { 0 }
  $problems = @()
  try {
    # 1. the "План игры" tile, and in it the "Готовые тактики" tile (the first)
    $shot = Send-Keys '' 600
    $found = $false
    foreach ($key in 'Right', 'Left') {
      for ($i = 0; $i -lt 8 -and -not $found; $i++) {
        if ((Read-FocusedTile $shot) -match '(?i)план|игры') { $found = $true } else { $shot = Send-Keys $key 800 }
      }
    }
    if (-not $found) { return 'the "Game plan" tile of the match menu was not found' }
    $null = Send-Keys 'Enter' 2500
    if (-not (Wait-Heading '(?i)план|игры')) { Exit-GamePlan; return 'the game plan screen did not open' }
    Start-Sleep -Seconds 2                                   # the tiles come up after the heading
    $shot = Send-Keys (Get-Repeat 'Left' 5) 250
    for ($i = 0; $i -lt 6 -and (Read-Region $shot (830 + $script:planDx) 770 660 46 $true 'ru') -notmatch '(?i)готов'; $i++) { $shot = Send-Keys 'Right' 1200 }
    if ((Read-Region $shot (830 + $script:planDx) 770 660 46 $true 'ru') -notmatch '(?i)готов') { Exit-GamePlan; return 'the "ready tactics" tile was not found' }
    $null = Send-Keys 'Enter' 2500
    if (-not (Wait-Heading '(?i)готов|тактик')) { Exit-GamePlan; return 'the ready tactics screen did not open' }

    # 2. each page: the list keeps its cursor, so from the top down to the page's row
    foreach ($page in $pages) {
      $null = Send-Keys (Get-Repeat 'Up' 6) 200
      $null = Send-Keys (Get-Repeat 'Down' $page.Row) 250
      $shot = Send-Keys '' 700
      $row = Find-PlanCursor $shot
      if ($row -lt 0 -or (Read-PlanLabel $shot $row) -notmatch "(?i)$($page.Heading)") { $problems += "$($page.Name): its entry was not found"; break }
      $null = Send-Keys 'Enter' 2500
      if (-not (Wait-Heading "(?i)$($page.Heading)")) { $problems += "$($page.Name): the page did not open"; break }
      $null = Send-Keys (Get-Repeat 'Up' 6) 200
      for ($i = 0; $i -lt $page.Settings.Count; $i++) {
        if ($i -gt 0) { $null = Send-Keys 'Down' 500 }
        $setting = $page.Settings[$i]
        $target = $Plan.($setting.Key)
        if ($null -eq $target) { continue }
        $why = Set-PlanRow $setting $target ([math]::Min($i, 3))
        if ($why) { $problems += $why }
      }
      $null = Send-Keys 'Esc' 2200
      if (-not (Wait-Heading '(?i)готов|тактик' 4)) { $problems += "$($page.Name): did not come back to the ready tactics"; break }
    }
    Exit-GamePlan
    return ($problems -join '; ')
  } catch {
    try { Exit-GamePlan } catch { $null = $_ }
    return 'game plan selection failed: ' + $_.Exception.Message
  }
}
