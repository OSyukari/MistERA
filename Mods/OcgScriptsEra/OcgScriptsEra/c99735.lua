local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,id,function(e,tp)
		if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
	end)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToHandAsCost,tp,LOCATION_SZONE,0,1,nil) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
		Duel.SendtoHand(Duel.SelectMatchingCard(tp,Card.IsAbleToHandAsCost,tp,LOCATION_SZONE,0,1,1,nil),nil,REASON_COST)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return M.spfilter(c,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_HAND)
	end)
	c:RegisterEffect(e)
	local mat=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_TO_GRAVE,nil,id+100000,function(_,tp)
		M.create(1-tp,LOCATION_DECK,3,M.standard)
	end)
	mat:SetProperty(EFFECT_FLAG_DELAY)
	mat:SetCondition(function() return c:IsReason(REASON_MATERIAL) and c:IsReason(REASON_FUSION+REASON_SYNCHRO+REASON_XYZ+REASON_LINK) end)
	c:RegisterEffect(mat)
	local gy=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,id+200000,function(_,tp) M.redraw(1-tp) end)
	gy:SetCost(M.banish)
	gy:SetCondition(function(_,tp) return Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0 end)
	c:RegisterEffect(gy)
end
