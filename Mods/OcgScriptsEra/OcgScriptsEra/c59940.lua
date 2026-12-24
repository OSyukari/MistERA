-- ビーストデザイアキング・モーザ・ドゥーグ
local s,id=GetID()
local SET_BL=SET_BESTIAL_LUST or 0xe6e
local FLAG_BM=ERA_FLAG_BROODMARE or 0xe0f7
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFunRep(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_BL),2,true)
	--Battle Phase Extra Deck Special Summon by shuffling 2 Bestial Lust monsters from field to Deck
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_QUICK_O)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetHintTiming(TIMING_BATTLE_START+TIMING_BATTLE_PHASE,TIMING_BATTLE_START+TIMING_BATTLE_PHASE)
	e0:SetCountLimit(1,id)
	e0:SetCondition(s.excon)
	e0:SetCost(s.excost)
	e0:SetTarget(s.extg)
	e0:SetOperation(s.exop)
	c:RegisterEffect(e0)
	--① End of opponent's Battle Phase: skip opponent's next Main Phase 2
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1:SetCode(EVENT_PHASE+PHASE_BATTLE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id+100000)
	e1:SetCondition(s.skipcon)
	e1:SetOperation(s.skipop)
	c:RegisterEffect(e1)
	--② Battle Phase: target 1 Broodmare you control; SS 1 Bestial Lust (except self) from hand/Deck/GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(TIMING_BATTLE_START+TIMING_BATTLE_PHASE,TIMING_BATTLE_START+TIMING_BATTLE_PHASE)
	e2:SetCountLimit(1,id+200000)
	e2:SetCondition(s.bpcon)
	e2:SetTarget(s.birthtg)
	e2:SetOperation(s.birthop)
	c:RegisterEffect(e2)
	--③ Battle destroy female: place in SZone as Broodmare, then SS Bestial Lust or search Quick-Play (no HOPT)
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,3))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_BATTLE_DESTROYING)
	e3:SetCondition(s.capcon)
	e3:SetTarget(s.captg)
	e3:SetOperation(s.capop)
	c:RegisterEffect(e3)
	--Direct attack sex event
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_BATTLE_DAMAGE)
	e4:SetCondition(s.dircon)
	e4:SetOperation(s.dirop)
	c:RegisterEffect(e4)
end
function s.isBroodmare(c)
	return c:IsLocation(LOCATION_ONFIELD) and c:IsFaceup() and c:GetFlagEffect(FLAG_BM)>0
end
function s.bpcon()
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function s.excon(e,tp,eg,ep,ev,re,r,rp)
	return s.bpcon() and Duel.IsExistingMatchingCard(s.isBroodmare,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.matfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeckAsCost()
end
function s.matcheck(sg,tp,fc)
	return Duel.GetLocationCountFromEx(tp,tp,sg,fc)>0
end
function s.excost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(s.matfilter,tp,LOCATION_MZONE,0,nil)
	if chk==0 then return g:CheckSubGroup(s.matcheck,2,2,tp,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local sg=g:SelectSubGroup(tp,s.matcheck,false,2,2,tp,c)
	Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.extg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false,POS_FACEUP_ATTACK) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_EXTRA)
end
function s.exop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		and Duel.SpecialSummon(c,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP_ATTACK)>0 then
		c:CompleteProcedure()
	end
end
function s.skipcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp and Duel.IsExistingMatchingCard(s.isBroodmare,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.skipop(e,tp,eg,ep,ev,re,r,rp)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_SKIP_M2)
	e1:SetTargetRange(0,1)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER) and not c:IsCode(id)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK)
end
function s.birthtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and s.isBroodmare(chkc) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingTarget(s.isBroodmare,tp,LOCATION_ONFIELD,0,1,nil)
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.isBroodmare,tp,LOCATION_ONFIELD,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE)
end
function s.birthop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then
		Era.Trigger(c,"birth",tc,0,c,tp)
	end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP_ATTACK) end
end
function s.deckmon(c,e,tp)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER)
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
		op=Duel.SelectOption(tp,aux.Stringid(id,4),aux.Stringid(id,5))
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
function s.dircon(e,tp,eg,ep,ev,re,r,rp)
	return ep~=tp and Duel.GetAttackTarget()==nil and Era.IsMale(e:GetHandler())
end
function s.dirop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"direct_attack",nil,0,c,tp)
end
