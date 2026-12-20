--79747 嫔镇急急如律令 (Pinzhen Urgent Edict)
local s,id=GetID()
function s.initial_effect(c)
	--① Choose 1 of 3 modes (each mode HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.sp1filter(c,e,tp)
	return c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.th2filter(c)
	return c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_SPELL+TYPE_TRAP) and not c:IsCode(id) and c:IsAbleToHand()
end
function s.sp3filter(c,e,p)
	return Era.PinzhenIsNonZombieFemale(c) and c:IsCanBeSpecialSummoned(e,0,p,false,false,POS_FACEDOWN_DEFENSE)
end

function s.canMode1(e,tp)
	return Duel.GetFlagEffect(tp,id+1)==0 and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.sp1filter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
end
function s.canMode2(e,tp)
	return Duel.GetFlagEffect(tp,id+2)==0
		and Duel.IsExistingMatchingCard(s.th2filter,tp,LOCATION_DECK,0,1,nil)
end
function s.canMode3(e,tp)
	if Duel.GetFlagEffect(tp,id+3)~=0 then return false end
	local selfOk=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.sp3filter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
	local oppOk=Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.sp3filter,1-tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,1-tp)
	return selfOk or oppOk
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=s.canMode1(e,tp)
	local b2=s.canMode2(e,tp)
	local b3=s.canMode3(e,tp)
	if chk==0 then return b1 or b2 or b3 end
	local ops={}
	local opvals={}
	if b1 then ops[#ops+1]=aux.Stringid(id,1); opvals[#opvals+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,2); opvals[#opvals+1]=2 end
	if b3 then ops[#ops+1]=aux.Stringid(id,3); opvals[#opvals+1]=3 end
	local sel=opvals[Duel.SelectOption(tp,table.unpack(ops))+1]
	e:SetLabel(sel)
	Duel.RegisterFlagEffect(tp,id+sel,RESET_PHASE+PHASE_END,0,1)
	if sel==1 then
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
	elseif sel==2 then
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	else
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,LOCATION_DECK+LOCATION_GRAVE)
	end
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local sel=e:GetLabel()
	if sel==1 then
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.sp1filter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp):GetFirst()
		if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1,true)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetValue(RESET_TURN_SET)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2,true)
			Duel.SpecialSummonComplete()
		end
	elseif sel==2 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.th2filter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	else
		local selfOk=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.sp3filter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
		local oppOk=Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.sp3filter),1-tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,1-tp)
		if not (selfOk or oppOk) then return end
		local targetPlayer=tp
		if selfOk and oppOk then
			local opt=Duel.SelectOption(tp,aux.Stringid(id,4),aux.Stringid(id,5))
			targetPlayer=(opt==0) and tp or (1-tp)
		elseif oppOk then
			targetPlayer=1-tp
		end
		Duel.Hint(HINT_SELECTMSG,targetPlayer,HINTMSG_SPSUMMON)
		local sc=Duel.SelectMatchingCard(targetPlayer,aux.NecroValleyFilter(s.sp3filter),targetPlayer,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,targetPlayer):GetFirst()
		if sc and Duel.SpecialSummon(sc,0,targetPlayer,targetPlayer,false,false,POS_FACEDOWN_DEFENSE)>0 then
			Era.Trigger(c,"luling",sc,0,c)
		end
	end
end
