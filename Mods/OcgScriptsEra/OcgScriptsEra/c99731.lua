local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,M.is,3,2,nil,nil,99)
	local function spell(tc) return M.spell(tc) and tc:IsAbleToHand() end
	local search=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,nil,function(e,tp)
		if M.search(tp,LOCATION_DECK,spell) then M.search(1-tp,LOCATION_DECK,spell) end
	end)
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	search:SetCountLimit(1)
	search:SetCost(s.detach)
	search:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(spell,tp,LOCATION_DECK,0,1,nil)
			and Duel.IsExistingMatchingCard(spell,tp,0,LOCATION_DECK,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,2,PLAYER_ALL,LOCATION_DECK)
	end)
	c:RegisterEffect(search)
	local attack=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_ATTACK_ANNOUNCE,LOCATION_MZONE,nil,function(e,tp)
		if Duel.NegateAttack() then Era.GenerateMC(tp,c) end
	end)
	attack:SetCondition(function(_,tp) return Duel.GetAttacker():IsControler(1-tp) end)
	attack:SetCost(s.detach)
	c:RegisterEffect(attack)
	local gain=M.effect(c,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_MZONE,nil,function(e,tp)
		if c:IsRelateToEffect(e) and c:IsFaceup() then Era.AddXyzMaterial(c,tp,1) end
	end)
	gain:SetCondition(function(_,tp,eg,ep,ev,re,r,rp)
		return rp~=tp and re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:IsActiveType(TYPE_SPELL) and M.is(re:GetHandler())
	end)
	c:RegisterEffect(gain)
	local function recycle(tc) return M.mon(tc) and tc:IsLevel(3) and tc:IsAbleToDeck() end
	local gy=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_TO_GRAVE,nil,id,function(e,tp)
		local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(Card.IsRelateToEffect,nil,e)
		if #g==3 and Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==3 then Duel.Draw(tp,1,REASON_EFFECT) end
	end)
	gy:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_CARD_TARGET)
	gy:SetCategory(CATEGORY_TODECK+CATEGORY_DRAW)
	gy:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return false end
		if chk==0 then return Duel.IsExistingTarget(recycle,tp,LOCATION_GRAVE,0,3,nil) and Duel.IsPlayerCanDraw(tp,1) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectTarget(tp,recycle,tp,LOCATION_GRAVE,0,3,3,nil)
		Duel.SetOperationInfo(0,CATEGORY_TODECK,g,3,0,0)
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
	end)
	c:RegisterEffect(gy)
end
function s.detach(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:CheckRemoveOverlayCard(tp,1,REASON_COST) end
	c:RemoveOverlayCard(tp,1,1,REASON_COST)
end
