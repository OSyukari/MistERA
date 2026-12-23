--ィークギア・アクメマネジメント (MadMachine Acme Management)
function c79892.initial_effect(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--Activate (Continuous Spell)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Main Phase (HOPT): choose 1 effect:
	--  (a) Send 1 MadMachine monster from Deck to GY, target 1 Female Machine you control -> arouse it, +1000 ATK, treated as MadMachine
	--  (b) Banish 2 MadMachine monsters from Hand/GY -> SS 1 Lv>=8 MadMachine from Hand/GY
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,79892)
	e1:SetTarget(c79892.efftg)
	e1:SetOperation(c79892.effop)
	c:RegisterEffect(e1)
end
function c79892.millfilter(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsAbleToGrave()
end
function c79892.femmac(c)
	return c:IsFaceup() and c:IsRace(RACE_MACHINE) and Era.IsFemale(c)
end
function c79892.rmfilter(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsAbleToRemove()
end
function c79892.spfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsLevelAbove(8)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c79892.canOpt1(tp)
	return Duel.IsExistingMatchingCard(c79892.millfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(c79892.femmac,tp,LOCATION_MZONE,0,1,nil)
end
function c79892.canOpt2(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return false end
	local rmg=Duel.GetMatchingGroup(c79892.rmfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,nil)
	if #rmg<2 then return false end
	local spg=Duel.GetMatchingGroup(c79892.spfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,nil,e,tp)
	for sc in aux.Next(spg) do
		if rmg:IsExists(function(tc) return tc~=sc end,2,nil) then return true end
	end
	return false
end
function c79892.efftg(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=c79892.canOpt1(tp)
	local b2=c79892.canOpt2(e,tp)
	if chk==0 then return b1 or b2 end
	local op=0
	if b1 and b2 then
		op=Duel.SelectOption(tp,aux.Stringid(79892,0),aux.Stringid(79892,1))
	elseif b1 then
		op=0
	else
		op=1
	end
	e:SetLabel(op)
	if op==0 then
		e:SetCategory(CATEGORY_TOGRAVE+CATEGORY_ATKCHANGE)
		Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
	else
		e:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
		Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,2,tp,LOCATION_HAND+LOCATION_GRAVE)
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
	end
end
function c79892.effop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local op=e:GetLabel()
	if op==0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local mg=Duel.SelectMatchingCard(tp,c79892.millfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #mg==0 or Duel.SendtoGrave(mg,REASON_EFFECT)==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		local tg=Duel.SelectMatchingCard(tp,c79892.femmac,tp,LOCATION_MZONE,0,1,1,nil)
		local tc=tg:GetFirst()
		if tc then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_ATTACK)
			e1:SetValue(1000)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_ADD_SETCODE)
			e2:SetValue(SET_MAD_MACHINE)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
			Era.SetAroused(tc,c,nil,true,Era.MadMachineDoer(tp,c,tc))
			-- JP L195–268. The aroused ally and the captive are different recipients.
			Era.MachineProduction(c,tp,"customize",Era.MadMachineDoer(tp,c,tc))
		end
	else
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local rmg=Duel.GetMatchingGroup(aux.NecroValleyFilter(c79892.rmfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,nil)
		local spg=Duel.GetMatchingGroup(aux.NecroValleyFilter(c79892.spfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,nil,e,tp)
		if #rmg<2 or #spg==0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=spg:FilterSelect(tp,function(x) return rmg:IsExists(function(y) return y~=x end,2,nil) end,1,1,nil):GetFirst()
		if not sc then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local rg=rmg:FilterSelect(tp,function(y) return y~=sc end,2,2,nil)
		if #rg==2 and Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)==2 then
			if Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP)>0 then
				-- JP L291–347. This arm prints before each action.
				Era.MachineProduction(c,tp,"produce",sc)
			end
		end
	end
end
