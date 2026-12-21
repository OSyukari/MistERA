-- Sealed Toy Fitter
local s,id=c39608,39608
function s.initial_effect(c)
	for _,loc in ipairs({LOCATION_DECK,LOCATION_GRAVE}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_IGNITION)
		e:SetLabel(loc)
		if loc==LOCATION_DECK then
			e:SetRange(LOCATION_HAND+LOCATION_MZONE)
			e:SetCountLimit(1,id)
			e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return c:IsAbleToGraveAsCost() end
				Duel.SendtoGrave(c,REASON_COST)
			end)
		else
			e:SetRange(LOCATION_GRAVE)
			e:SetCost(aux.bfgcost)
		end
		e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
				and Duel.IsExistingMatchingCard(s.filter,tp,e:GetLabel(),0,1,nil,tp) end
		end)
		e:SetOperation(s.place)
		c:RegisterEffect(e)
	end
end
function s.filter(c,tp)
	return Era.Toys.isToy(c) and c:IsCanBePlacedOnField(tp)
end
function s.place(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.filter),tp,e:GetLabel(),0,1,1,nil,tp):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then Era.Toys.react(tc) end
end
