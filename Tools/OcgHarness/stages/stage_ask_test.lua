--Stage events prototype (no core change):
--  Stage.Notify -> Debug.Message, reaches the host through the core's message callback (type 2).
--  Stage.Ask    -> Duel.SelectOption with descriptions in a reserved range; the host shows the event and answers the index.
--Test rule: at the start of every Standby Phase the turn player is asked; answer 0 recovers DuelCtx.love LP,
--answer 1 takes 100 damage.
Stage=Stage or {}
Stage.ASK_BASE=0xE0000000
function Stage.Notify(id)
	Debug.Message("stage:"..id)
end
function Stage.Ask(tp,id,count)
	local opts={}
	for i=0,count-1 do opts[#opts+1]=Stage.ASK_BASE+id*16+i end
	return Duel.SelectOption(tp,table.unpack(opts))
end
DuelCtx=DuelCtx or { love=0 }
local e1=Effect.GlobalEffect()
e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e1:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e1:SetOperation(function(e,tp)
	local p=Duel.GetTurnPlayer()
	Stage.Notify("standby_"..p)
	if Stage.Ask(p,1,2)==0 then
		Duel.Recover(p,DuelCtx.love,REASON_EFFECT)
	else
		Duel.Damage(p,100,REASON_EFFECT)
	end
end)
Duel.RegisterEffect(e1,0)
