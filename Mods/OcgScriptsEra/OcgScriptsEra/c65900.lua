-- Rapid Action, Report Later
local s,id=c65900,65900
local sources=LOCATION_DECK+LOCATION_MZONE+LOCATION_GRAVE
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e:SetTarget(s.target)
	e:SetOperation(s.place)
	c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>(e:GetHandler():IsLocation(LOCATION_HAND) and 1 or 0)
		and Duel.IsExistingMatchingCard(Era.MillenniumPlaceable,tp,sources,0,1,nil,tp) end
end
function s.place(e,tp)
	local max=Duel.GetFieldGroupCount(tp,0,LOCATION_ONFIELD)>0 and 2 or 1
	Era.MillenniumSelectPlace(e,tp,sources,Era.MillenniumPlaceable,nil,max)
end
