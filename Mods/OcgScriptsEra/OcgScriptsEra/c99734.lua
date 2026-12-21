local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,id,function(e,tp)
		if not c:IsRelateToEffect(e) or Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)==0 then return end
		M.create(1-tp,LOCATION_DECK,2,M.standard)
		Duel.Draw(1-tp,1,REASON_EFFECT)
		Duel.Draw(tp,1,REASON_EFFECT)
	end)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_DRAW)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return M.spfilter(c,e,tp) and Duel.IsPlayerCanDraw(tp,1) and Duel.IsPlayerCanDraw(1-tp,1) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_HAND)
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,PLAYER_ALL,1)
	end)
	c:RegisterEffect(e)
	local loc=LOCATION_HAND+LOCATION_GRAVE+LOCATION_EXTRA
	local function valid(tc,e,tp) return M.mon(tc) and not tc:IsExtraDeckMonster() and M.spfilter(tc,e,tp) end
	local sp=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,nil,id+100000,function(e,tp)
		M.summonOne(e,tp,loc,valid)
	end)
	sp:SetCategory(CATEGORY_SPECIAL_SUMMON)
	sp:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(valid,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
	end)
	M.summon(c,sp)
	local function deck(tc) return M.is(tc) and not tc:IsExtraDeckMonster() and tc:IsAbleToDeck() end
	local gy=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,id+200000,function(e,tp)
		local f=aux.NecroValleyFilter(deck)
		if not Duel.IsExistingMatchingCard(f,tp,0,LOCATION_GRAVE,3,nil) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectMatchingCard(tp,f,tp,0,LOCATION_GRAVE,3,3,nil)
		if Duel.SendtoDeck(g,1-tp,SEQ_DECKTOP,REASON_EFFECT)>1 then Duel.SortDecktop(tp,1-tp,#g) end
	end)
	gy:SetCost(M.banish)
	gy:SetCategory(CATEGORY_TODECK)
	gy:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(deck,tp,0,LOCATION_GRAVE,3,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,3,1-tp,LOCATION_GRAVE)
	end)
	c:RegisterEffect(gy)
end
