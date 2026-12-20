-- Seminar Secretary Noa
local s,id=c6006,6006
function s.initial_effect(c)
	Era.SeminarLink(c,id)
	Era.MillenniumTrigger(c,id,s.search,s.target,CATEGORY_TOHAND+CATEGORY_SEARCH)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetDescription(aux.Stringid(id,1))
	e:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e:SetCountLimit(1,id)
	e:SetCost(s.cost)
	e:SetTarget(s.placetg)
	e:SetOperation(function(e,tp)
		Era.MillenniumSelectPlace(e,tp,LOCATION_DECK+LOCATION_GRAVE,Era.MillenniumPlaceable)
	end)
	c:RegisterEffect(e)
end
local sources=LOCATION_DECK+LOCATION_SZONE+LOCATION_GRAVE
function s.filter(c)
	return (not c:IsLocation(LOCATION_SZONE) or c:GetSequence()<5)
		and Era.MillenniumMonster(c) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,sources,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,sources)
end
function s.search(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.filter),tp,sources,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		local c=g:GetFirst()
		if c:IsLocation(LOCATION_HAND) then Duel.ConfirmCards(1-tp,g) end
	end
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD)
end
function s.placetg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Era.MillenniumPlaceable,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,tp) end
end
