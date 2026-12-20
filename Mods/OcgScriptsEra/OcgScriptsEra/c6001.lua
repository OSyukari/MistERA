-- C&C Callsign 02 Karin
local s,id=c6001,6001
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,0))
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e:SetCountLimit(1,id)
	e:SetCondition(function(e,tp)
		return Duel.IsExistingMatchingCard(Era.MillenniumMonster,tp,LOCATION_ONFIELD,0,1,nil,Era.SET_CC)
	end)
	e:SetCost(s.cost)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and e:GetHandler():IsCanBePlacedOnField(tp) end
	end)
	e:SetOperation(function(e,tp)
		local c=e:GetHandler()
		if c:IsRelateToEffect(e) then Era.MillenniumPlace(e,tp,c) end
	end)
	c:RegisterEffect(e)
	Era.MillenniumTrigger(c,id,s.search,s.target,CATEGORY_SEARCH+CATEGORY_TOHAND,true,false,1)
	Era.CCSummon(c,id)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,c) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD,c)
end
function s.filter(c)
	return c:IsSetCard(Era.SET_MILLENNIUM) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
	local lock=Effect.CreateEffect(e:GetHandler())
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(1,0)
	lock:SetTarget(function(e,c) return not c:IsSetCard(Era.SET_MILLENNIUM) end)
	lock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(lock,tp)
end
