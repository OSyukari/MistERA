--ィークギア・ラクシュリーメイドノイド (MadMachine Luxury Maidnoid)
function c39907.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	aux.AddFusionProcMix(c,true,true,c39907.mat1,c39907.mat2,c39907.mat2)
	--Alt Extra Deck Summon (HOPT): Tribute 1 Lv>=8 MadMachine + 2 Female Machines you control
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_RELEASE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,39907)
	e0:SetTarget(c39907.exstg)
	e0:SetOperation(c39907.exsop)
	c:RegisterEffect(e0)
	--① Non-Fusion MadMachine monsters you control gain 300 ATK per Female monster in your GY
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(LOCATION_MZONE,0)
	e1:SetTarget(c39907.bufftg)
	e1:SetValue(c39907.atkval)
	c:RegisterEffect(e1)
	--② When your non-Fusion MadMachine monster attacks, opp cannot activate effects until end of Damage Step
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e2:SetCode(EFFECT_CANNOT_ACTIVATE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(0,1)
	e2:SetCondition(c39907.actcon)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	--③ On battle destroy opp monster (HOPT): revive 1 MadMachine monster from your GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetCode(EVENT_BATTLE_DESTROYING)
	e3:SetCountLimit(1,39907+100)
	e3:SetCondition(aux.bdocon)
	e3:SetTarget(c39907.revtg)
	e3:SetOperation(c39907.revop)
	c:RegisterEffect(e3)
	--④ Quick (HOPT): when opp activates monster effect, banish 1 Female from either GY -> negate & banish, SS 139907 Token
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_NEGATE+CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e4:SetType(EFFECT_TYPE_QUICK_O)
	e4:SetCode(EVENT_CHAINING)
	e4:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1,39907+200)
	e4:SetCondition(c39907.negcon)
	e4:SetCost(c39907.negcost)
	e4:SetTarget(c39907.negtg)
	e4:SetOperation(c39907.negop)
	c:RegisterEffect(e4)
end
function c39907.mat1(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsLevelAbove(8)
end
function c39907.mat2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39907.rel1(c,tp,sc)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE) and c:IsLevelAbove(8) and c:IsReleasableByEffect()
		and Duel.IsExistingMatchingCard(c39907.rel2,tp,LOCATION_MZONE,0,2,c)
end
function c39907.rel2(c)
	return c:IsFaceup() and c:IsRace(RACE_MACHINE) and Era.IsFemale(c) and c:IsReleasableByEffect()
end
function c39907.exstg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.IsExistingMatchingCard(c39907.rel1,tp,LOCATION_MZONE,0,1,nil,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,nil,3,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39907.exsop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g1=Duel.SelectMatchingCard(tp,c39907.rel1,tp,LOCATION_MZONE,0,1,1,nil,tp,c)
	local tc=g1:GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g2=Duel.SelectMatchingCard(tp,c39907.rel2,tp,LOCATION_MZONE,0,2,2,tc)
	if #g2<2 then return end
	g1:Merge(g2)
	if Duel.Release(g1,REASON_EFFECT)==3 and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 then
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then Era.MachineIntake(c,tc) end
		end
	end
end
function c39907.bufftg(e,c)
	return c:IsSetCard(SET_MAD_MACHINE) and not c:IsType(TYPE_FUSION)
end
function c39907.gyfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39907.atkval(e,c)
	return Duel.GetMatchingGroupCount(c39907.gyfem,e:GetHandlerPlayer(),LOCATION_GRAVE,0,nil)*300
end
function c39907.actcon(e)
	local a=Duel.GetAttacker()
	return a and a:IsControler(e:GetHandlerPlayer()) and a:IsSetCard(SET_MAD_MACHINE) and not a:IsType(TYPE_FUSION)
end
function c39907.revfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39907.revtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_GRAVE) and chkc:IsControler(tp) and c39907.revfilter(chkc,e,tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingTarget(c39907.revfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectTarget(tp,c39907.revfilter,tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	e:SetLabelObject(e:GetHandler():GetBattleTarget())
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,0,0)
end
function c39907.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		local defeated=e:GetLabelObject()
		if defeated then Era.Trigger(c,"restore",defeated,0,c) end
	end
end
function c39907.rmfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemoveAsCost()
end
function c39907.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
end
function c39907.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39907.rmfem,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,c39907.rmfem,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil)
	local rc=g:GetFirst()
	e:SetLabel(Era.OriginCode(rc),Era.OriginOwner(rc))
	Duel.Remove(rc,POS_FACEUP,REASON_COST)
end
function c39907.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsRelateToEffect(re) and re:GetHandler():IsAbleToRemove() then
		Duel.SetOperationInfo(0,CATEGORY_REMOVE,eg,1,0,0)
	end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,0)
	end
end
function c39907.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rcode,rowner=e:GetLabel()
	if Duel.NegateActivation(ev) then
		if re:GetHandler():IsRelateToEffect(re) then
			Duel.Remove(eg,POS_FACEUP,REASON_EFFECT)
		end
		if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
			local tk=Duel.CreateToken(tp,139907)
			if tk and Duel.SpecialSummon(tk,0,tp,tp,false,false,POS_FACEUP)>0 then
				if rcode and rcode>0 then
					Era.SetStoredCharacter(tk,c,rcode,rowner)
				end
				Era.Trigger(c,"guard",tk,0,c)
			end
		end
	end
end
