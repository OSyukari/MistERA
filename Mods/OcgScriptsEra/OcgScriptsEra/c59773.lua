--マカラ・ドラグマーラ (Makara Dogmarra)
function c59773.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcCodeFun(c,39773,c59773.matfilter,1,true,true)
	--① On Fusion Summon (HOPT): add 1 "Dogmarra" card from your GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,59773)
	e1:SetCondition(c59773.thcon)
	e1:SetTarget(c59773.thtg)
	e1:SetOperation(c59773.thop)
	c:RegisterEffect(e1)
	--② Main Phase (HOPT): Tribute this card; SS up to 3 "Dogmarra Kama Token" (159773) to opponent's field in Attack Position
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,59773+200000000)
	e2:SetCost(c59773.tkcost)
	e2:SetTarget(c59773.tktg)
	e2:SetOperation(c59773.tkop)
	c:RegisterEffect(e2)
	--③ Opponent's End Phase (HOPT), in GY: return this to Extra Deck; SS 1 Level 4 or 8 LIGHT Spellcaster Female from Deck/GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOEXTRA+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,59773+200)
	e3:SetCondition(c59773.spcon)
	e3:SetTarget(c59773.sptg)
	e3:SetOperation(c59773.spop)
	c:RegisterEffect(e3)
end
function c59773.matfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c59773.thcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION)
end
function c59773.thfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsAbleToHand()
end
function c59773.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59773.thfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end
function c59773.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59773.thfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function c59773.tkcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsReleasable() end
	Duel.Release(c,REASON_COST)
end
function c59773.tktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,159773,SET_DOGMARRA,TYPES_TOKEN_MONSTER,1500,1500,4,RACE_SPELLCASTER,ATTRIBUTE_LIGHT,POS_FACEUP_ATTACK,1-tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOKEN,nil,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,0)
end
function c59773.tkop(e,tp,eg,ep,ev,re,r,rp)
	local ft=math.min(3,Duel.GetLocationCount(1-tp,LOCATION_MZONE))
	if ft<=0 or not Duel.IsPlayerCanSpecialSummonMonster(tp,159773,SET_DOGMARRA,TYPES_TOKEN_MONSTER,1500,1500,4,RACE_SPELLCASTER,ATTRIBUTE_LIGHT,POS_FACEUP_ATTACK,1-tp) then return end
	if Duel.IsPlayerAffectedByEffect(tp,59822133) then ft=1 end
	for i=1,ft do
		local token=Duel.CreateToken(tp,159773)
		Duel.SpecialSummonStep(token,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)
	end
	Duel.SpecialSummonComplete()
end
function c59773.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
end
function c59773.spfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and (c:IsLevel(4) or c:IsLevel(8))
		and c:IsRace(RACE_SPELLCASTER) and c:IsAttribute(ATTRIBUTE_LIGHT) and Era.IsFemale(c)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c59773.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToExtra() and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c59773.spfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TOEXTRA,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c59773.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59773.spfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
