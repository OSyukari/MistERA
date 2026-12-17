--Boss revival prototype (uses the Mist Era core hook Duel.SetWinIntercept):
--the first time player 1 hits 0 LP the boss comes back with 4000 LP; after that, normal win rules apply.
Duel.SetWinIntercept(true)
BossRevived=false
local e1=Effect.GlobalEffect()
e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e1:SetCode(EVENT_ADJUST)
e1:SetCondition(function() return not BossRevived and Duel.GetLP(1)<=0 end)
e1:SetOperation(function()
	BossRevived=true
	Debug.Message("stage:boss_revive")
	Duel.SetLP(1,4000)
	Duel.SetWinIntercept(false)
end)
Duel.RegisterEffect(e1,0)
