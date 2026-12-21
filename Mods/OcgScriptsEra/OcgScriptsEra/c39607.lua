-- Queen of the Sealed Toys
local s,id=c39607,39607
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,id)
	e:SetCondition(function(_,tp) return Era.Toys.count(tp)>0 end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
	end)
	e:SetOperation(function(e,tp)
		local c=e:GetHandler()
		if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
	end)
	c:RegisterEffect(e)
	local search=Effect.CreateEffect(c)
	search:SetType(EFFECT_TYPE_IGNITION)
	search:SetRange(LOCATION_MZONE)
	search:SetCountLimit(1,id+100000)
	search:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	search:SetCost(s.cost)
	search:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Era.Toys.searchable,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,id) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
	end)
	search:SetOperation(function(_,tp) Era.Toys.search(tp,id,LOCATION_DECK+LOCATION_GRAVE) end)
	c:RegisterEffect(search)
	local shield=Effect.CreateEffect(c)
	shield:SetType(EFFECT_TYPE_FIELD)
	shield:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	shield:SetRange(LOCATION_MZONE)
	shield:SetTargetRange(LOCATION_ONFIELD,0)
	shield:SetTarget(function(_,tc) return tc:IsSetCard(SET_SEALED_TOYS) and not tc:IsCode(id) end)
	shield:SetValue(function(_,re,r) return bit.band(r,REASON_BATTLE+REASON_EFFECT)~=0 and 1 or 0 end)
	c:RegisterEffect(shield)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local function filter(c) return Era.Toys.isToy(c) and c:IsAbleToGraveAsCost() end
	if chk==0 then return Duel.IsExistingMatchingCard(filter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	Duel.SendtoGrave(Duel.SelectMatchingCard(tp,filter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,1,nil),REASON_COST)
end
