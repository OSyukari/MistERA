--E.R.A.ShadDOLL.Fusion
function c79531.initial_effect(c)
	--Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Main Phase (HOPT): Fusion Summon 1 "Shaddoll" Fusion using "Shaddoll" monsters from hand/field (+ Extra Deck if a female Monster Card is on field/GY)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(79531,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,79531)
	e1:SetTarget(c79531.fstg)
	e1:SetOperation(c79531.fsop)
	c:RegisterEffect(e1)
	--② While you control a "Shaddoll" Fusion Monster: opponent's monsters must attack, cannot attack directly, and must attack "Shaddoll" Fusions or face-down Defense monsters
	local e2a=Effect.CreateEffect(c)
	e2a:SetType(EFFECT_TYPE_FIELD)
	e2a:SetCode(EFFECT_MUST_ATTACK)
	e2a:SetRange(LOCATION_SZONE)
	e2a:SetTargetRange(0,LOCATION_MZONE)
	e2a:SetCondition(c79531.atkcon)
	c:RegisterEffect(e2a)
	local e2b=e2a:Clone()
	e2b:SetCode(EFFECT_CANNOT_DIRECT_ATTACK)
	c:RegisterEffect(e2b)
	local e2c=Effect.CreateEffect(c)
	e2c:SetType(EFFECT_TYPE_FIELD)
	e2c:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
	e2c:SetRange(LOCATION_SZONE)
	e2c:SetTargetRange(0,LOCATION_MZONE)
	e2c:SetCondition(c79531.atkcon)
	e2c:SetValue(c79531.atktg)
	c:RegisterEffect(e2c)
	--③ Destruction replacement (HOPT): send 1 other "Shaddoll" card from hand/field (or Deck/ED if female opponent duelist) to GY without triggering its effects
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EFFECT_DESTROY_REPLACE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1,79531+100)
	e3:SetTarget(c79531.reptg)
	e3:SetValue(c79531.repval)
	e3:SetOperation(c79531.repop)
	c:RegisterEffect(e3)
end
function c79531.femalemon(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function c79531.hasfemale(tp)
	return Duel.IsExistingMatchingCard(c79531.femalemon,tp,LOCATION_ONFIELD+LOCATION_GRAVE,LOCATION_ONFIELD+LOCATION_GRAVE,1,nil)
end
function c79531.filter0(c)
	return c:IsSetCard(SET_SHADDOLL) and c:IsType(TYPE_MONSTER) and c:IsCanBeFusionMaterial() and c:IsAbleToGrave()
end
function c79531.filter1(c,e)
	return c:IsSetCard(SET_SHADDOLL) and not c:IsImmuneToEffect(e)
end
function c79531.filter2(c,e,tp,m,f,chkf)
	return c:IsType(TYPE_FUSION) and c:IsSetCard(SET_SHADDOLL) and (not f or f(c))
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) and c:CheckFusionMaterial(m,nil,chkf)
end
function c79531.fstg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local chkf=tp
		local mg1=Duel.GetFusionMaterial(tp):Filter(Card.IsSetCard,nil,SET_SHADDOLL)
		if c79531.hasfemale(tp) then
			local mg2=Duel.GetMatchingGroup(c79531.filter0,tp,LOCATION_EXTRA,0,nil)
			mg1:Merge(mg2)
		end
		local res=Duel.IsExistingMatchingCard(c79531.filter2,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg1,nil,chkf)
		if not res then
			local ce=Duel.GetChainMaterial(tp)
			if ce~=nil then
				local fgroup=ce:GetTarget()
				local mg3=fgroup(ce,e,tp):Filter(Card.IsSetCard,nil,SET_SHADDOLL)
				local mf=ce:GetValue()
				res=Duel.IsExistingMatchingCard(c79531.filter2,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg3,mf,chkf)
			end
		end
		return res
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c79531.fsop(e,tp,eg,ep,ev,re,r,rp)
	local chkf=tp
	local mg1=Duel.GetFusionMaterial(tp):Filter(c79531.filter1,nil,e)
	if c79531.hasfemale(tp) then
		local mg2=Duel.GetMatchingGroup(c79531.filter0,tp,LOCATION_EXTRA,0,nil):Filter(c79531.filter1,nil,e)
		mg1:Merge(mg2)
	end
	local sg1=Duel.GetMatchingGroup(c79531.filter2,tp,LOCATION_EXTRA,0,nil,e,tp,mg1,nil,chkf)
	local mg3=nil
	local sg2=nil
	local ce=Duel.GetChainMaterial(tp)
	if ce~=nil then
		local fgroup=ce:GetTarget()
		mg3=fgroup(ce,e,tp):Filter(Card.IsSetCard,nil,SET_SHADDOLL)
		local mf=ce:GetValue()
		sg2=Duel.GetMatchingGroup(c79531.filter2,tp,LOCATION_EXTRA,0,nil,e,tp,mg3,mf,chkf)
	end
	if #sg1>0 or (sg2~=nil and #sg2>0) then
		local sg=sg1:Clone()
		if sg2 then sg:Merge(sg2) end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tg=sg:Select(tp,1,1,nil)
		local tc=tg:GetFirst()
		if sg1:IsContains(tc) and (sg2==nil or not sg2:IsContains(tc) or not Duel.SelectYesNo(tp,ce:GetDescription())) then
			local mat1=Duel.SelectFusionMaterial(tp,tc,mg1,nil,chkf)
			tc:SetMaterial(mat1)
			Duel.SendtoGrave(mat1,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
			Duel.BreakEffect()
			Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)
		else
			local mat2=Duel.SelectFusionMaterial(tp,tc,mg3,nil,chkf)
			local fop=ce:GetOperation()
			fop(ce,e,tp,tc,mat2)
		end
		tc:CompleteProcedure()
	end
end
function c79531.fusfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_SHADDOLL) and c:IsType(TYPE_FUSION)
end
function c79531.atkcon(e)
	return Duel.IsExistingMatchingCard(c79531.fusfilter,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end
function c79531.atktg(e,a,c)
	if c:IsFacedown() and c:IsDefensePos() then return false end
	if c:IsFaceup() and c:IsSetCard(SET_SHADDOLL) and c:IsType(TYPE_FUSION) then return false end
	return true
end
function c79531.repfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsOnField() and c:IsSetCard(SET_SHADDOLL)
		and c:IsReason(REASON_BATTLE+REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function c79531.sendfilter(c,e)
	return c~=e:GetHandler() and c:IsSetCard(SET_SHADDOLL) and c:IsAbleToGrave() and not c:IsStatus(STATUS_DESTROY_CONFIRMED)
end
function c79531.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local loc=LOCATION_HAND+LOCATION_ONFIELD
	if Era.IsFemaleOpponentDuelist(tp) then loc=loc+LOCATION_DECK+LOCATION_EXTRA end
	if chk==0 then return eg:IsExists(c79531.repfilter,1,nil,tp)
		and Duel.IsExistingMatchingCard(c79531.sendfilter,tp,loc,0,1,nil,e) end
	if Duel.SelectEffectYesNo(tp,e:GetHandler(),96) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,c79531.sendfilter,tp,loc,0,1,1,nil,e)
		e:SetLabelObject(g:GetFirst())
		return true
	end
	return false
end
function c79531.repval(e,c)
	return c79531.repfilter(c,e:GetHandlerPlayer())
end
function c79531.repop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	if tc then
		--REASON_RULE: sent without triggering "sent to GY by card effect" effects
		Duel.SendtoGrave(tc,REASON_RULE+REASON_REPLACE)
	end
end
