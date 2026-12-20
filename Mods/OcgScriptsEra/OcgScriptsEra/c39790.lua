--ルードラゴンメイド『ラドリー』 (Lewd Dragonmaid "Laundry")
function c39790.initial_effect(c)
	Era.InitLewdDragonmaid(c,39790,ATTRIBUTE_WATER,700,{13171876,49575521,2060,12060},49575521)
	--① On Xyz Summon: Shuffle up to 2 cards from the GYs into the Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(39790,1))
	e1:SetCategory(CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39790)
	e1:SetCondition(c39790.tdcon)
	e1:SetTarget(c39790.tdtg)
	e1:SetOperation(c39790.tdop)
	c:RegisterEffect(e1)
	--② Quick, Main Phase: +1 Xyz material, shuffle 1 opp field card into Deck (up to 2 if Awakened); then if <=2 mats, destroy self
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(39790,2))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e2:SetCountLimit(1,39790+100000)
	e2:SetCondition(c39790.retcon)
	e2:SetTarget(c39790.rettg)
	e2:SetOperation(c39790.retop)
	c:RegisterEffect(e2)
end
function c39790.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
end
function c39790.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,PLAYER_ALL,LOCATION_GRAVE)
end
function c39790.tdop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsAbleToDeck),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,2,nil)
	if #g>0 then
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
function c39790.retcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsMainPhase()
end
function c39790.rettg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,1-tp,LOCATION_ONFIELD)
end
function c39790.retop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local awakened=c:IsRelateToEffect(e) and Era.IsDragonmaidAwakened(c)
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"feed",c,0,c)
	end
	local maxct=awakened and 2 or 1
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,1,maxct,nil)
	if #g>0 then
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
	if c:IsRelateToEffect(e) and c:IsFaceup() and c:GetOverlayCount()<=2 then
		Duel.BreakEffect()
		Duel.Destroy(c,REASON_EFFECT)
	end
end
