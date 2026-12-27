-- Sugar Rush Pharmacist
local s,id=c59682,59682
function s.initial_effect(c)
	aux.AddFusionProcCodeRep(c,179680,2,false,false)
	Era.Sugar.extra(c,s.cycle,id+100000,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsPlayerCanDraw(tp,2) end
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,2)
	end)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCategory(CATEGORY_DECKDES)
	e:SetCountLimit(1,id)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsPlayerCanDiscardDeck(tp,3) end
		Duel.SetOperationInfo(0,CATEGORY_DECKDES,nil,0,tp,3)
	end)
	e:SetOperation(function(e,tp) Duel.DiscardDeck(tp,3,REASON_EFFECT) end)
	c:RegisterEffect(e)
end
function s.cycle(e,tp)
	if Duel.Draw(tp,2,REASON_EFFECT)==2 then
		Duel.DiscardHand(tp,nil,2,2,REASON_EFFECT+REASON_DISCARD)
	end
end
