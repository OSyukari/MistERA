-- ビーストデザイア・バルグ
local s,id=GetID()
local SET_BL=SET_BESTIAL_LUST or 0xe6e
local FLAG_BM=ERA_FLAG_BROODMARE or 0xe0f7
function s.initial_effect(c)
	--① Battle Phase: SS self from hand in Attack Position
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_HAND)
	e1:SetHintTiming(TIMING_BATTLE_START+TIMING_BATTLE_PHASE,TIMING_BATTLE_START+TIMING_BATTLE_PHASE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.bpcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Battle destroy female: place in SZone as Broodmare, then SS Bestial Lust or search Quick-Play (no HOPT per JP ERB)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_BATTLE_DESTROYING)
	e2:SetCondition(s.capcon)
	e2:SetTarget(s.captg)
	e2:SetOperation(s.capop)
	c:RegisterEffect(e2)
	--③ On Summon/SS: place 79950 from hand/Deck/GY face-up in SZone
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_SUMMON_SUCCESS)
	e3:SetCountLimit(1,id+200000)
	e3:SetCondition(s.dencon)
	e3:SetTarget(s.dentg)
	e3:SetOperation(s.denop)
	c:RegisterEffect(e3)
	local e3b=e3:Clone()
	e3b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e3b)
	--Direct attack sex event
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_BATTLE_DAMAGE)
	e4:SetCondition(s.dircon)
	e4:SetOperation(s.dirop)
	c:RegisterEffect(e4)
end
function s.bpcon()
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)
	end
end
function s.deckmon(c,e,tp)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER) and not c:IsCode(id)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK)
end
function s.deckqp(c)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_QUICKPLAY) and c:IsAbleToHand()
end
function s.capcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	return c:IsRelateToBattle() and bc and Era.IsFemale(bc)
		and bc:IsLocation(LOCATION_GRAVE) and bc:IsReason(REASON_BATTLE)
end
function s.captg(e,tp,eg,ep,ev,re,r,rp,chk)
	local bc=e:GetHandler():GetBattleTarget()
	local canSS=Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.deckmon,tp,LOCATION_DECK,0,1,nil,e,tp)
	local canAdd=Duel.IsExistingMatchingCard(s.deckqp,tp,LOCATION_DECK,0,1,nil)
	if chk==0 then return bc and not bc:IsHasEffect(EFFECT_NECRO_VALLEY)
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and (canSS or canAdd) end
	bc:CreateEffectRelation(e)
	Duel.SetOperationInfo(0,CATEGORY_LEAVE_GRAVE,bc,1,0,0)
end
function s.placeBroodmare(tc,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		return false
	end
	local reset=RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET
	local e1=Effect.CreateEffect(tc)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetCode(EFFECT_CHANGE_TYPE)
	e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	e1:SetReset(reset)
	tc:RegisterEffect(e1)
	tc:RegisterFlagEffect(FLAG_BM,reset,0,1)
	return true
end
function s.capop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if not bc or not bc:IsRelateToEffect(e) or bc:IsHasEffect(EFFECT_NECRO_VALLEY) then return end
	if not s.placeBroodmare(bc,tp) then return end
	Era.Trigger(c,"capture",bc,0,c,tp)
	local canSS=Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.deckmon,tp,LOCATION_DECK,0,1,nil,e,tp)
	local canAdd=Duel.IsExistingMatchingCard(s.deckqp,tp,LOCATION_DECK,0,1,nil)
	if not canSS and not canAdd then return end
	local op=0
	if canSS and canAdd then
		op=Duel.SelectOption(tp,aux.Stringid(id,3),aux.Stringid(id,4))
	elseif canAdd then
		op=1
	end
	if op==0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,s.deckmon,tp,LOCATION_DECK,0,1,1,nil,e,tp)
		if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP_ATTACK) end
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.deckqp,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
	end
end
function s.denfilter(c)
	return c:IsCode(79950) and not c:IsForbidden()
end
function s.dencon(e,tp,eg,ep,ev,re,r,rp)
	return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79950) end,tp,LOCATION_SZONE,0,1,nil)
end
function s.dentg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.denfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
end
function s.denop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not s.dencon(e,tp) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.denfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if tc then Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) end
end
function s.dircon(e,tp,eg,ep,ev,re,r,rp)
	return ep~=tp and Duel.GetAttackTarget()==nil and Era.IsMale(e:GetHandler())
end
function s.dirop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"direct_attack",nil,0,c,tp)
end
