--ルードラゴンメイド『ナサリー』 (Lewd Dragonmaid "Nurse")
function c39789.initial_effect(c)
	Era.InitLewdDragonmaid(c,39789,ATTRIBUTE_EARTH,700,{40398073,76782778,2059,12059},76782778)
	--① On Xyz Summon while you control another "Dragonmaid" monster: Draw 1
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(39789,1))
	e1:SetCategory(CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39789)
	e1:SetCondition(c39789.drcon)
	e1:SetTarget(c39789.drtg)
	e1:SetOperation(c39789.drop)
	c:RegisterEffect(e1)
	--② Quick, Main Phase: +1 Xyz material, SS 1 Level 4 or lower Dragon from Deck (any Level Dragon if Awakened)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(39789,2))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e2:SetCountLimit(1,39789+100000)
	e2:SetCondition(c39789.spcon)
	e2:SetTarget(c39789.sptg)
	e2:SetOperation(c39789.spop)
	c:RegisterEffect(e2)
end
function c39789.drfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DRAGONMAID)
end
function c39789.drcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
		and Duel.IsExistingMatchingCard(c39789.drfilter,tp,LOCATION_MZONE,0,1,e:GetHandler())
end
function c39789.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end
	Duel.SetTargetPlayer(tp)
	Duel.SetTargetParam(1)
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function c39789.drop(e,tp,eg,ep,ev,re,r,rp)
	local p,d=Duel.GetChainInfo(0,CHAININFO_TARGET_PLAYER,CHAININFO_TARGET_PARAM)
	Duel.Draw(p,d,REASON_EFFECT)
end
function c39789.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsMainPhase()
end
function c39789.spfilter(c,e,tp,awakened)
	return c:IsRace(RACE_DRAGON) and (awakened or c:IsLevelBelow(4))
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39789.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39789.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp,Era.IsDragonmaidAwakened(e:GetHandler())) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function c39789.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local awakened=c:IsRelateToEffect(e) and Era.IsDragonmaidAwakened(c)
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"feed",c,0,c)
	end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39789.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp,awakened)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
