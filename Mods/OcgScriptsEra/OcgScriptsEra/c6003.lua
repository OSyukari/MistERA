-- C&C Callsign 04 Toki
local s,id=c6003,6003
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetDescription(aux.Stringid(id,0))
	e:SetRange(LOCATION_GRAVE)
	e:SetCountLimit(1,id)
	e:SetCondition(function(e,tp) return Duel.IsExistingMatchingCard(Era.MillenniumLink,tp,LOCATION_ONFIELD,0,1,nil) end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and e:GetHandler():IsCanBePlacedOnField(tp) end
	end)
	e:SetOperation(s.place)
	c:RegisterEffect(e)
	Era.MillenniumTrigger(c,id,s.fromHandOrGrave,s.target,nil,true,false,1)
	Era.CCSummon(c,id)
end
function s.highLink(c)
	return c:IsFaceup() and c:IsType(TYPE_LINK) and Era.BACost(c)>=4
end
function s.place(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Era.MillenniumPlace(e,tp,c)
		and Duel.IsExistingMatchingCard(s.highLink,tp,LOCATION_MZONE,0,1,nil)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(Era.MillenniumPlaceable,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,tp) end
end
function s.fromHandOrGrave(e,tp)
	Era.MillenniumSelectPlace(e,tp,LOCATION_HAND+LOCATION_GRAVE,Era.MillenniumPlaceable)
end
