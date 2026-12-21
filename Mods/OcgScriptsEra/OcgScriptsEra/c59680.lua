-- Sugar Rush Pastry Chef
local s,id=c59680,59680
function s.initial_effect(c)
	aux.AddSynchroProcedure(c,nil,aux.NonTuner(nil),1)
	Era.Sugar.extra(c,function(_,tp) Era.Sugar.change(1-tp,1) end)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e:SetCode(EVENT_SPSUMMON_SUCCESS)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	e:SetCountLimit(1,id)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	e:SetOperation(function(e,tp) Era.Sugar.search(tp,LOCATION_DECK,s.filter) end)
	c:RegisterEffect(e)
end
function s.filter(c)
	return (c:IsSetCard(SET_SUGAR_RUSH) or Era.Sugar.trip(c)) and c:IsAbleToHand()
end
