local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,6,function(g) return g:IsExists(M.is,1,nil) end)
	local function other(tc) return not M.is(tc) and tc:IsAbleToRemove() end
	local sp=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,nil,id,function(e,tp)
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(other),tp,0,LOCATION_GRAVE,nil)
		if #g>0 then Duel.Remove(g,POS_FACEUP,REASON_EFFECT) end
		if Duel.GetMatchingGroupCount(M.is,tp,0,LOCATION_GRAVE,nil)>=10 then
			local h=Duel.GetMatchingGroup(other,tp,0,LOCATION_HAND,nil)
			if #h>0 then Duel.Remove(h,POS_FACEUP,REASON_EFFECT) end
		end
	end)
	sp:SetProperty(EFFECT_FLAG_DELAY)
	sp:SetCategory(CATEGORY_REMOVE)
	sp:SetCondition(function(_,tp) return c:IsSummonType(SUMMON_TYPE_LINK) and Duel.GetFieldGroupCount(tp,0,LOCATION_GRAVE)>0 end)
	c:RegisterEffect(sp)
	local function valid(tc) return M.is(tc) and tc:IsAbleToDeck() end
	local ban=M.effect(c,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_MZONE,id+100000,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,1,nil)
		if #g>0 then Duel.Remove(g,POS_FACEUP,REASON_EFFECT) end
	end)
	ban:SetCategory(CATEGORY_TODECK+CATEGORY_REMOVE)
	ban:SetProperty(EFFECT_FLAG_CARD_TARGET)
	ban:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE) and valid(chkc) end
		if chk==0 then return Duel.IsExistingTarget(valid,tp,LOCATION_GRAVE,0,1,nil)
			and Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectTarget(tp,valid,tp,LOCATION_GRAVE,0,1,1,nil)
		Duel.SetOperationInfo(0,CATEGORY_TODECK,g,1,0,0)
		Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_ONFIELD)
	end)
	c:RegisterEffect(ban)
	for _,code in ipairs({EFFECT_CANNOT_BE_EFFECT_TARGET,EFFECT_INDESTRUCTABLE_EFFECT}) do
		local d=Effect.CreateEffect(c)
		d:SetType(EFFECT_TYPE_FIELD)
		d:SetCode(code)
		d:SetRange(LOCATION_MZONE)
		d:SetTargetRange(LOCATION_ONFIELD,0)
		d:SetTarget(function(e,tc) return M.face(tc) end)
		d:SetValue(1)
		c:RegisterEffect(d)
	end
end
