local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,3,function(g) return g:IsExists(M.is,1,nil) end)
	local sp=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,nil,id,function(e,tp)
		local gy=Duel.GetMatchingGroup(M.normal,tp,0,LOCATION_GRAVE,nil)
		if #gy==0 then return end
		local copies=Group.CreateGroup()
		for tc in aux.Next(gy) do copies:AddCard(Era.CreateCardCopy(1-tp,tc:GetOriginalCode(),Era.CopyIdentity(tc))) end
		local n=Duel.SendtoDeck(copies,1-tp,SEQ_DECKSHUFFLE,REASON_EFFECT)
		if n>0 then
			Era.Trigger(c,"expose",nil,n)
			M.redraw(1-tp)
		end
	end)
	sp:SetProperty(EFFECT_FLAG_DELAY)
	sp:SetCondition(function(_,tp) return c:IsSummonType(SUMMON_TYPE_LINK) and Duel.IsExistingMatchingCard(M.normal,tp,0,LOCATION_GRAVE,1,nil) end)
	c:RegisterEffect(sp)
	local function valid(tc) return M.is(tc) and tc:IsAbleToHand() end
	local gy=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,id+100000,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if tc and tc:IsRelateToEffect(e) and Duel.SendtoHand(tc,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,tc) end
	end)
	gy:SetCategory(CATEGORY_TOHAND)
	gy:SetProperty(EFFECT_FLAG_CARD_TARGET)
	gy:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE) and valid(chkc) end
		if chk==0 then return Duel.IsExistingTarget(valid,tp,LOCATION_GRAVE,0,1,nil) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectTarget(tp,valid,tp,LOCATION_GRAVE,0,1,1,nil)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,g,1,0,0)
	end)
	c:RegisterEffect(gy)
	local des=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_TO_HAND,LOCATION_MZONE,id+200000,function(e,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local g=Duel.SelectMatchingCard(tp,nil,tp,0,LOCATION_ONFIELD,1,1,nil)
		if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
	end)
	des:SetProperty(EFFECT_FLAG_DELAY)
	des:SetCategory(CATEGORY_DESTROY)
	des:SetCondition(function(_,tp,eg) return eg:IsExists(Card.IsControler,1,nil,1-tp) end)
	des:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local g=Duel.GetFieldGroup(tp,0,LOCATION_ONFIELD)
		if chk==0 then return #g>0 end
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
	end)
	c:RegisterEffect(des)
end
