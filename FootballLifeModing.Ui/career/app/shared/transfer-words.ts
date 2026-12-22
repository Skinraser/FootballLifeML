/** Where a deal that fell through broke, in words (CareerGame.Collapses: seller, player, money). */
export function stageWord(stage: string | null) {
  return stage === 'seller' ? 'His club said no' : stage === 'player' ? 'He would not come' : stage === 'money' ? 'Money' : 'Fell through';
}

/** What the fee on a deal that fell through was: the price a club asked that the buyer could not meet, else what was offered. */
export function feeWord(stage: string | null, reason: string | null) {
  return stage === 'seller' && reason?.startsWith('asked') ? 'asked' : 'offered';
}

/** The reason on a deal that fell through, as it reads after its stage ("Money · the fee was more than they had"). */
export function reasonWord(stage: string | null, reason: string | null) {
  if (stage === 'money') return reason === 'fee' ? 'the fee was more than they had' : reason === 'wage' ? 'his wages were more than they could pay' : reason ?? '';
  return reason ?? '';
}
