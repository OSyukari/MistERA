--岩戸隠しの淫社殿 (Lewd Shrine of the Hidden Rock-Cave)
--JP 79500_岩戸隠しの淫社殿.ERB
local s,id=GetID()
local OHIME=81260679
local ARAHIME=75771170

function s.initial_effect(c)
	--① Activate: banish all "Mikanko" Ritual Monsters from hand/Deck/GY, then SS 1 "Mikanko" non-Ritual Effect Monster; if hand banished, optional search "Mikanko" Spell
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.acttg)
	e1:SetOperation(s.actop)
	c:RegisterEffect(e1)
	--② Main Phase: target 1 face-up "Mikanko" monster; pay half LP, it gains ATK equal to LP paid
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_ATKCHANGE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCountLimit(1,id+100)
	e2:SetTarget(s.atktg)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
	--③ Battle destroy trigger: SS destroyed monster in Defense; if Female, treat as "Mikanko" and gain LP equal to original ATK
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RECOVER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_BATTLE_DESTROYING)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCountLimit(1,id+200)
	e3:SetCondition(s.capcon)
	e3:SetTarget(s.captg)
	e3:SetOperation(s.capop)
	c:RegisterEffect(e3)
	--④ Continuous: face-up Female monsters you control are in contact (接可)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetRange(LOCATION_FZONE)
	e4:SetTargetRange(LOCATION_MZONE,0)
	e4:SetTarget(s.touchtg)
	Era.ContinuousTouch(c,e4)
end

function s.ritfilter(c)
	return c:IsSetCard(SET_MIKANKO) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER) and c:IsAbleToRemove()
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_MIKANKO) and c:IsType(TYPE_EFFECT) and not c:IsType(TYPE_RITUAL)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.thfilter(c)
	return c:IsSetCard(SET_MIKANKO) and c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE)
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local rg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.ritfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,nil)
	local ritualMask=0
	local handBanished=false
	if #rg>0 then
		if rg:IsExists(Card.IsCode,1,nil,OHIME) then ritualMask=ritualMask+1 end
		if rg:IsExists(Card.IsCode,1,nil,ARAHIME) then ritualMask=ritualMask+2 end
		local hrg=rg:Filter(Card.IsLocation,nil,LOCATION_HAND)
		if Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)>0 then
			handBanished=hrg:IsExists(Card.IsLocation,1,nil,LOCATION_REMOVED)
		end
	end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp)
		local tc=sg:GetFirst()
		if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
			Era.Trigger(c,"activate",tc,ritualMask,nil,tp)
		end
	end
	if handBanished and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local tg=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #tg>0 then
			Duel.SendtoHand(tg,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,tg)
		end
	end
end

function s.mikankofilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIKANKO)
end
function s.atktg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.mikankofilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.mikankofilter,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,s.mikankofilter,tp,LOCATION_MZONE,0,1,1,nil)
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local pay=math.floor(Duel.GetLP(tp)/2)
	if pay<=0 then return end
	Duel.PayLPCost(tp,pay)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(pay)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e1)
	Era.Trigger(c,"ritual",tc,0,nil,tp)
end

function s.capfilter(c,tp)
	if not (c:IsControler(tp) and c:IsSetCard(SET_MIKANKO)) then return false end
	local bc=c:GetBattleTarget()
	return bc and bc:IsControler(1-tp) and bc:IsLocation(LOCATION_GRAVE)
end
function s.capcon(e,tp,eg,ep,ev,re,r,rp)
	local g=eg:Filter(s.capfilter,nil,tp)
	if #g==0 then return false end
	local ac=g:GetFirst()
	e:SetLabelObject(ac)
	return true
end
function s.captg(e,tp,eg,ep,ev,re,r,rp,chk)
	local ac=e:GetLabelObject()
	local bc=ac and ac:GetBattleTarget()
	if chk==0 then
		return bc and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and bc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE)
	end
	Duel.SetTargetCard(bc)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,bc,1,1-tp,LOCATION_GRAVE)
end
function s.capop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local ac=e:GetLabelObject()
	local bc=Duel.GetFirstTarget()
	if not bc or not bc:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local hasMikanko=Duel.IsExistingMatchingCard(s.mikankofilter,tp,LOCATION_MZONE,0,1,nil) and 1 or 0
	if Duel.SpecialSummon(bc,0,tp,tp,false,false,POS_FACEUP_DEFENSE)>0 then
		if Era.IsFemale(bc) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_ADD_SETCODE)
			e1:SetValue(SET_MIKANKO)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			bc:RegisterEffect(e1)
			local atk=bc:GetBaseAttack()
			if atk>0 then Duel.Recover(tp,atk,REASON_EFFECT) end
			Era.Trigger(c,"capture",bc,hasMikanko,ac,tp)
		end
	end
end

function s.touchtg(e,tc)
	return tc:IsFaceup() and Era.IsFemale(tc)
end
