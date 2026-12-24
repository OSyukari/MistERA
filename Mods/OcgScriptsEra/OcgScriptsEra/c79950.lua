-- 獣欲盛るねぐら
local s,id=GetID()
local SET_BL=SET_BESTIAL_LUST or 0xe6e
local FLAG_BM=ERA_FLAG_BROODMARE or 0xe0f7
function s.initial_effect(c)
	--Activate (may also apply Effect ① immediately during Battle Phase)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetTarget(s.acttg)
	e0:SetOperation(s.actop)
	c:RegisterEffect(e0)
	--① Battle Phase: search 1 Bestial Lust monster, then optionally SS 1 female to opponent's field negated
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_SZONE)
	e1:SetHintTiming(TIMING_BATTLE_START+TIMING_BATTLE_PHASE,TIMING_BATTLE_START+TIMING_BATTLE_PHASE)
	e1:SetCondition(s.bpcon)
	e1:SetCost(s.thcost)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② Destroy replace: send 1 Broodmare you control to GY instead
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_CONTINUOUS+EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetCode(EFFECT_DESTROY_REPLACE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTarget(s.reptg)
	e2:SetOperation(s.repop)
	c:RegisterEffect(e2)
	--③a Bestial Lust monsters gain 500 ATK per Broodmare you control
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(LOCATION_MZONE,0)
	e3:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_BL))
	e3:SetValue(s.atkval)
	c:RegisterEffect(e3)
	--③b While you control a Broodmare, opponent monsters are changed to Attack Position and must attack
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_SET_POSITION)
	e4:SetRange(LOCATION_SZONE)
	e4:SetTargetRange(0,LOCATION_MZONE)
	e4:SetCondition(s.bmcon)
	e4:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD)
	e5:SetCode(EFFECT_MUST_ATTACK)
	e5:SetRange(LOCATION_SZONE)
	e5:SetTargetRange(0,LOCATION_MZONE)
	e5:SetCondition(s.bmcon)
	c:RegisterEffect(e5)
	--Reaction sex event on phase transitions (JP リアクション効果 L194-258)
	for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
		local r=Effect.CreateEffect(c)
		r:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		r:SetCode(EVENT_PHASE_START+phase)
		r:SetRange(LOCATION_SZONE)
		r:SetCondition(s.reactcon)
		r:SetOperation(s.reactop)
		c:RegisterEffect(r)
	end
end
function s.isBroodmare(c)
	return c:IsLocation(LOCATION_ONFIELD) and c:IsFaceup() and c:GetFlagEffect(FLAG_BM)>0
end
function s.bmcon(e)
	return Duel.IsExistingMatchingCard(s.isBroodmare,e:GetHandlerPlayer(),LOCATION_ONFIELD,0,1,nil)
end
function s.atkval(e)
	return Duel.GetMatchingGroupCount(s.isBroodmare,e:GetHandlerPlayer(),LOCATION_ONFIELD,0,nil)*500
end
function s.bpcon()
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function s.thfilter(c)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	if s.bpcon() and Duel.GetFlagEffect(tp,id)==0
		and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		e:SetLabel(1)
		e:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_SPECIAL_SUMMON)
		Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	else
		e:SetLabel(0)
		e:SetCategory(0)
	end
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	if e:GetLabel()==1 then s.thop(e,tp,eg,ep,ev,re,r,rp) end
end
function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,id)==0 end
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.femspfilter(c,e,tp)
	if not c:IsType(TYPE_MONSTER) or not Era.IsFemale(c) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(1-tp,tp,nil,c)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
	end
	return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g==0 or Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return end
	Duel.ConfirmCards(1-tp,g)
	if not Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
		and Duel.IsExistingMatchingCard(s.femspfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA,0,1,nil,e,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tc=Duel.SelectMatchingCard(tp,s.femspfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA,0,1,1,nil,e,tp):GetFirst()
		if tc and Duel.SpecialSummonStep(tc,0,tp,1-tp,tc:IsLocation(LOCATION_EXTRA),false,POS_FACEUP) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=e1:Clone()
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			tc:RegisterEffect(e2)
			Duel.SpecialSummonComplete()
		end
	end
end
function s.repfilter(c)
	return s.isBroodmare(c) and c:IsAbleToGrave()
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsReason(REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
		and Duel.IsExistingMatchingCard(s.repfilter,tp,LOCATION_ONFIELD,0,1,c) end
	if Duel.SelectEffectYesNo(tp,c,96) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,s.repfilter,tp,LOCATION_ONFIELD,0,1,1,c)
		e:SetLabelObject(g:GetFirst())
		return true
	end
	return false
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	if tc then Duel.SendtoGrave(tc,REASON_EFFECT+REASON_REPLACE) end
end
function s.reactcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and not c:IsDisabled() and s.bmcon(e)
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bms={}
	for i=0,4 do
		local tc=Duel.GetFieldCard(tp,LOCATION_SZONE,i)
		if tc and s.isBroodmare(tc) then bms[#bms+1]=tc end
	end
	for i=0,6 do
		local tc=Duel.GetFieldCard(tp,LOCATION_MZONE,i)
		if tc and s.isBroodmare(tc) then bms[#bms+1]=tc end
	end
	if #bms==0 then return end
	local king=Duel.GetFirstMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(59940) end,tp,LOCATION_MZONE,0,nil)
	if king then
		for _,bm in ipairs(bms) do
			Era.Trigger(c,"reaction_king",bm,0,king,tp)
		end
		return
	end
	local beasts={}
	for i=0,6 do
		local tc=Duel.GetFieldCard(tp,LOCATION_MZONE,i)
		if tc and tc:IsFaceup() and tc:IsSetCard(SET_BL) then beasts[#beasts+1]=tc end
	end
	if #beasts==0 then return end
	for _,bm in ipairs(bms) do
		for idx,beast in ipairs(beasts) do
			Era.Trigger(c,idx==1 and "reaction_pack" or "reaction_pack_more",bm,0,beast,tp)
		end
	end
end
