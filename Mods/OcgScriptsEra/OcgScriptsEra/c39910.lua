--ィークギア・スレイヴチェインプルマシン (MadMachine Slave Chain Pull Machine)
function c39910.initial_effect(c)
	Era.MachineEnd(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① From hand (HOPT): SS 1 Female from your GY/opp GY (negated) or choose 1 Female on your field, then equip this card to it
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,39910)
	e1:SetTarget(c39910.eqtg)
	e1:SetOperation(c39910.eqop)
	c:RegisterEffect(e1)
	--② While face-up in MZONE or SZONE (HOPT): Fusion Summon using monsters from Hand/Field/S&T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e2:SetCountLimit(1,39910+100)
	e2:SetTarget(c39910.fustg)
	e2:SetOperation(c39910.fusop)
	c:RegisterEffect(e2)
	--③ Equipped monster is treated as a "MadMachine" card
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_EQUIP)
	e3:SetCode(EFFECT_ADD_SETCODE)
	e3:SetValue(SET_MAD_MACHINE)
	c:RegisterEffect(e3)
end
function c39910.eqfieldfilter(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function c39910.eqgyfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39910.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return false end
		local hasField=Duel.IsExistingMatchingCard(c39910.eqfieldfilter,tp,LOCATION_MZONE,0,1,nil)
		local hasGy=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(c39910.eqgyfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp)
		return hasField or hasGy
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function c39910.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local g=Duel.GetMatchingGroup(c39910.eqfieldfilter,tp,LOCATION_MZONE,0,nil)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		g:Merge(Duel.GetMatchingGroup(aux.NecroValleyFilter(c39910.eqgyfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,nil,e,tp))
	end
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if not tc then return end
	if tc:IsLocation(LOCATION_GRAVE) then
		if Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=e1:Clone()
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			tc:RegisterEffect(e2)
		end
		Duel.SpecialSummonComplete()
	end
	if tc:IsLocation(LOCATION_MZONE) and tc:IsFaceup() and Duel.Equip(tp,c,tc) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetValue(function(eff,mc) return mc==tc end)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e1)
		Era.Trigger(c,"tow",tc,0,c)
	end
end
function c39910.matfilter(c,e)
	return (c:IsLocation(LOCATION_HAND+LOCATION_MZONE) or (c:IsLocation(LOCATION_SZONE) and c:IsFaceup() and c:GetOriginalType()&TYPE_MONSTER~=0))
		and c:IsCanBeFusionMaterial() and not c:IsImmuneToEffect(e)
end
function c39910.fusfilter(c,e,tp,m,f,chkf)
	return c:IsType(TYPE_FUSION) and (not f or f(c))
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) and c:CheckFusionMaterial(m,nil,chkf)
end
function c39910.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local chkf=tp
		local mg1=Duel.GetMatchingGroup(c39910.matfilter,tp,LOCATION_HAND+LOCATION_MZONE+LOCATION_SZONE,0,nil,e)
		local res=Duel.IsExistingMatchingCard(c39910.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg1,nil,chkf)
		if not res then
			local ce=Duel.GetChainMaterial(tp)
			if ce~=nil then
				local fgroup=ce:GetTarget()
				local mg2=fgroup(ce,e,tp)
				local mf=ce:GetValue()
				res=Duel.IsExistingMatchingCard(c39910.fusfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg2,mf,chkf)
			end
		end
		return res
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c39910.fusop(e,tp,eg,ep,ev,re,r,rp)
	local chkf=tp
	local mg1=Duel.GetMatchingGroup(c39910.matfilter,tp,LOCATION_HAND+LOCATION_MZONE+LOCATION_SZONE,0,nil,e)
	local sg1=Duel.GetMatchingGroup(c39910.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg1,nil,chkf)
	local mg2,sg2=nil,nil
	local ce=Duel.GetChainMaterial(tp)
	if ce~=nil then
		local fgroup=ce:GetTarget()
		mg2=fgroup(ce,e,tp)
		local mf=ce:GetValue()
		sg2=Duel.GetMatchingGroup(c39910.fusfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg2,mf,chkf)
	end
	if #sg1>0 or (sg2~=nil and #sg2>0) then
		local sg=sg1:Clone()
		if sg2 then sg:Merge(sg2) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tc=sg:Select(tp,1,1,nil):GetFirst()
		if sg1:IsContains(tc) and (sg2==nil or not sg2:IsContains(tc) or not Duel.SelectYesNo(tp,ce:GetDescription())) then
			local mat1=Duel.SelectFusionMaterial(tp,tc,mg1,nil,chkf)
			tc:SetMaterial(mat1)
			Duel.SendtoGrave(mat1,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
			Duel.BreakEffect()
			Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)
		else
			local mat2=Duel.SelectFusionMaterial(tp,tc,mg2,nil,chkf)
			local fop=ce:GetOperation()
			fop(ce,e,tp,tc,mat2)
		end
		if tc:IsLocation(LOCATION_MZONE) and tc:IsFaceup() then
			tc:CompleteProcedure()
			Era.MachineFusionIntake(tc)
		end
	end
end
