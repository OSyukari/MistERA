-- Climax Magic Boost (79812)
-- JP 79812_絶頂魔導加速.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	-- ①: Choose 1 of 3 options (each HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.disfilter(c)
	return (c:IsSetCard(SET_CLIMAX_MAGIC) or Era.IsEraCard(c)) and c:IsDiscardable()
end
function s.plfilter(c)
	return c:IsSetCard(SET_CLIMAX_MAGIC) and c:IsType(TYPE_PENDULUM) and not c:IsForbidden()
end
function s.ctfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_CLIMAX_MAGIC) and c:IsCanAddCounter(0x1,3)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local exc=e:GetHandler()
	local hasDis=Duel.IsExistingMatchingCard(s.disfilter,tp,LOCATION_HAND,0,1,exc)
	local b1=Duel.GetFlagEffect(tp,id)==0 and hasDis
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>(exc:IsLocation(LOCATION_HAND) and 1 or 0)
		and Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil)
	local b2=Duel.GetFlagEffect(tp,id+100000)==0
		and Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil)
	local b3=Duel.GetFlagEffect(tp,id+200000)==0 and hasDis and Duel.IsPlayerCanDraw(tp,2)
	if chk==0 then return b1 or b2 or b3 end
	local ops,vals={},{}
	if b1 then ops[#ops+1]=aux.Stringid(id,0); vals[#vals+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,1); vals[#vals+1]=2 end
	if b3 then ops[#ops+1]=aux.Stringid(id,2); vals[#vals+1]=3 end
	local sel=vals[Duel.SelectOption(tp,table.unpack(ops))+1]
	e:SetLabel(sel)
	if sel==1 then
		Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_HANDES)
	elseif sel==2 then
		Duel.RegisterFlagEffect(tp,id+100000,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_COUNTER)
		Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,3,0,0x1)
	else
		Duel.RegisterFlagEffect(tp,id+200000,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_HANDES+CATEGORY_DRAW)
		Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,2)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local sel=e:GetLabel()
	local c=e:GetHandler()
	if sel==1 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
		local dg=Duel.SelectMatchingCard(tp,s.disfilter,tp,LOCATION_HAND,0,1,1,nil)
		if #dg>0 and Duel.SendtoGrave(dg,REASON_EFFECT+REASON_DISCARD)>0
			and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
			local tc=Duel.SelectMatchingCard(tp,s.plfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,1,nil):GetFirst()
			if tc then Era.ClimaxMagic.PlaceInSZone(tc,tp,tp) end
		end
	elseif sel==2 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		local tc=Duel.SelectMatchingCard(tp,s.ctfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,1,nil):GetFirst()
		if tc and tc:AddCounter(0x1,3) then
			local paired=Era.IsFemale(tc) and Era.ClimaxMagic.OwnerHasPenis(tp)
			Era.Trigger(c,paired and "boost_sex" or "boost_mark",tc,3,nil,tp)
		end
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
		local dg=Duel.SelectMatchingCard(tp,s.disfilter,tp,LOCATION_HAND,0,1,1,nil)
		if #dg>0 and Duel.SendtoGrave(dg,REASON_EFFECT+REASON_DISCARD)>0 then
			Duel.Draw(tp,2,REASON_EFFECT)
		end
	end
end
