--ィークギア・リビルドテックノイド (MadMachine Rebuild Technoid)
function c39909.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	aux.AddFusionProcMix(c,true,true,c39909.mat1,c39909.mat2)
	--Alt Extra Deck Summon (HOPT): Tribute 1 MadMachine + 1 Female Machine you control
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_RELEASE+CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,39909)
	e0:SetTarget(c39909.exstg)
	e0:SetOperation(c39909.exsop)
	c:RegisterEffect(e0)
	--① On Special Summon (HOPT): SS 1 monster from opp Hand/GY/Deck/EX to opp field (ignoring summoning conditions), then SS 1 MadMachine from hand & grant taunt to opp highest-ATK monster
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39909+100)
	e1:SetTarget(c39909.sptg)
	e1:SetOperation(c39909.spop)
	c:RegisterEffect(e1)
	--② OPT Main Phase (HOPT): Tribute 1 other Female you control -> SS MadMachine from Deck with Level = tributed Level + 2
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39909+200)
	e2:SetCost(c39909.upcost)
	e2:SetTarget(c39909.uptg)
	e2:SetOperation(c39909.upop)
	c:RegisterEffect(e2)
	--③ Quick Main Phase in GY (HOPT): if only opp controls monsters, banish this + 1 Female from either GY -> SS 1 MadMachine from Deck
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetHintTiming(0,TIMING_MAIN_END)
	e3:SetCountLimit(1,39909+300)
	e3:SetCondition(c39909.emcon)
	e3:SetCost(c39909.emcost)
	e3:SetTarget(c39909.emtg)
	e3:SetOperation(c39909.emop)
	c:RegisterEffect(e3)
end
function c39909.mat1(c)
	return c:IsSetCard(SET_MAD_MACHINE)
end
function c39909.mat2(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c39909.rel1(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE) and c:IsReleasableByEffect()
		and Duel.IsExistingMatchingCard(c39909.rel2,tp,LOCATION_MZONE,0,1,c)
end
function c39909.rel2(c)
	return c:IsFaceup() and c:IsRace(RACE_MACHINE) and Era.IsFemale(c) and c:IsReleasableByEffect()
end
function c39909.exstg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.IsExistingMatchingCard(c39909.rel1,tp,LOCATION_MZONE,0,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,nil,2,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39909.exsop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g1=Duel.SelectMatchingCard(tp,c39909.rel1,tp,LOCATION_MZONE,0,1,1,nil,tp)
	local tc=g1:GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g2=Duel.SelectMatchingCard(tp,c39909.rel2,tp,LOCATION_MZONE,0,1,1,tc)
	if #g2==0 then return end
	g1:Merge(g2)
	if Duel.Release(g1,REASON_EFFECT)==2 and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 then
		if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			if tc:GetFlagEffect(ERA_FLAG_ORIGIN_CODE)>0 then Era.MachineIntake(c,tc) end
		end
	end
end
function c39909.oppspfilter(c,e,tp)
	if not c:IsType(TYPE_MONSTER) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(1-tp,tp,nil,c)>0 and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
	end
	return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,1-tp)
end
function c39909.handmm(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39909.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39909.oppspfilter,tp,0,LOCATION_HAND+LOCATION_GRAVE+LOCATION_DECK+LOCATION_EXTRA,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_HAND+LOCATION_GRAVE+LOCATION_DECK+LOCATION_EXTRA)
end
function c39909.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(c39909.oppspfilter,tp,0,LOCATION_HAND+LOCATION_GRAVE+LOCATION_DECK+LOCATION_EXTRA,nil,e,tp)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sg=g:Select(tp,1,1,nil)
	local oc=sg:GetFirst()
	if oc and Duel.SpecialSummon(oc,0,tp,1-tp,true,false,POS_FACEUP)>0 then
		Era.Trigger(c,"deploy",oc,0,c)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(c39909.handmm,tp,LOCATION_HAND,0,1,nil,e,tp) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local hg=Duel.SelectMatchingCard(tp,c39909.handmm,tp,LOCATION_HAND,0,1,1,nil,e,tp)
			if #hg>0 then
				Duel.SpecialSummon(hg,0,tp,tp,false,false,POS_FACEUP)
			end
		end
		--Grant taunt to opp's highest-ATK monster
		local og=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
		if #og>0 then
			local maxg=og:GetMaxGroup(Card.GetAttack)
			local target=maxg:GetFirst()
			if target then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_FIELD)
				e1:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
				e1:SetRange(LOCATION_MZONE)
				e1:SetTargetRange(0,LOCATION_MZONE)
				e1:SetValue(function(eff,tc) return tc~=eff:GetHandler() end)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				target:RegisterEffect(e1)
			end
		end
	end
end
function c39909.upfilter(c,e,tp,lv)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:GetLevel()==lv+2
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39909.uprel(c,e,tp)
	return c:IsFaceup() and Era.IsFemale(c) and c:GetLevel()>0 and c:IsReleasable()
		and Duel.GetMZoneCount(tp,c)>0
		and Duel.IsExistingMatchingCard(c39909.upfilter,tp,LOCATION_DECK,0,1,nil,e,tp,c:GetLevel())
end
function c39909.upcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(c39909.uprel,tp,LOCATION_MZONE,0,1,c,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g=Duel.SelectMatchingCard(tp,c39909.uprel,tp,LOCATION_MZONE,0,1,1,c,e,tp)
	e:SetLabel(g:GetFirst():GetLevel())
	e:SetLabelObject(g:GetFirst())
	Duel.Release(g,REASON_COST)
end
function c39909.uptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function c39909.upop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local lv=e:GetLabel()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39909.upfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp,lv)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.MachineIntake(tc,e:GetLabelObject())
		Era.Trigger(c,"upgrade",tc,0,c)
	end
end
function c39909.emcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
		and Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
		and Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)>0
end
function c39909.emrm(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemoveAsCost()
end
function c39909.emcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToRemoveAsCost()
		and Duel.IsExistingMatchingCard(c39909.emrm,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,c39909.emrm,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,c)
	g:AddCard(c)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function c39909.emfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39909.emtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39909.emfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end
function c39909.emop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39909.emfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP) end
end
